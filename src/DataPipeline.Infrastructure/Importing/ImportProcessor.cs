using DataPipeline.Core.Entities;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DataPipeline.Infrastructure.Importing;

/// <summary>Imports one uploaded file and records the outcome on its job.</summary>
public class ImportProcessor(
    AppDbContext db, SalesRecordWriter writer, ImportFileStore files, IOptions<ImportOptions> options,
    ILogger<ImportProcessor> logger)
{
    private const int MaxRawDataLength = 4000;

    /// <summary>
    /// Runs a job, or continues one that was interrupted. If cancelled, the job stays Running so that it
    /// can be continued later.
    /// </summary>
    public async Task RunAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.ImportJobs.SingleAsync(j => j.Id == jobId, cancellationToken);
        if (job.Status == ImportStatus.Pending)
        {
            job.Start();
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            logger.LogInformation("Continuing import {JobId} after row {Rows}", jobId, job.TotalRows);
        }

        try
        {
            await using (var file = files.OpenRead(jobId))
            {
                // TotalRows is saved together with each batch, so it says exactly where to continue.
                var batches = SalesCsvReader.ReadAsync(file, cancellationToken)
                    .Skip(checked((int)job.TotalRows))
                    .Chunk(options.Value.BatchSize);
                await foreach (var batch in batches.WithCancellation(cancellationToken))
                    await SaveBatchAsync(job, batch, cancellationToken);
            }

            job.Complete();
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Import {JobId} failed", jobId);

            // Reload, so the counts match what was really saved.
            db.ChangeTracker.Clear();
            job = await db.ImportJobs.SingleAsync(j => j.Id == jobId, cancellationToken);
            job.Fail(exception switch
            {
                InvalidImportException => exception.Message,
                FileNotFoundException or DirectoryNotFoundException => "The uploaded file is no longer available.",
                _ => "The import stopped because of an unexpected error."
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        files.Delete(jobId);
    }

    private async Task SaveBatchAsync(ImportJob job, SalesCsvRow[] rows, CancellationToken cancellationToken)
    {
        var errors = new List<ImportError>();
        var valid = new List<(SalesCsvRow Row, SalesRecord Record)>(rows.Length);
        foreach (var row in rows)
        {
            var (record, problems) = SalesRowValidator.Validate(row, job.Id);
            if (record is null)
                errors.Add(NewError(job.Id, row, string.Join("; ", problems)));
            else
                valid.Add((row, record));
        }

        // Rows, errors and counts are saved together, so the counts always match the data.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var results = await writer.SaveAsync(job.Id, valid.ConvertAll(v => v.Record), cancellationToken);
        for (var i = 0; i < results.Length; i++)
        {
            if (results[i] == SaveResult.RepeatedInFile)
                errors.Add(NewError(job.Id, valid[i].Row, "This order and product appear earlier in the file"));
        }

        job.TotalRows += rows.Length;
        job.SavedRows += results.Count(r => r == SaveResult.Saved);
        job.SkippedRows += results.Count(r => r == SaveResult.AlreadyImported);
        job.FailedRows += errors.Count;
        db.ImportErrors.AddRange(errors);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // Forget saved errors; otherwise memory grows with the file.
        db.ChangeTracker.Clear();
        db.Attach(job);
    }

    private static ImportError NewError(Guid jobId, SalesCsvRow row, string reason)
    {
        var raw = row.RawData.Replace('\0', '\uFFFD'); // PostgreSQL cannot store \0
        return new ImportError
        {
            ImportJobId = jobId,
            RowNumber = row.RowNumber,
            Reason = reason,
            RawData = raw.Length > MaxRawDataLength ? raw[..MaxRawDataLength] : raw
        };
    }
}
