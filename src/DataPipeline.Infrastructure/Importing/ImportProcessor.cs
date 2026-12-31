using DataPipeline.Core.Entities;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DataPipeline.Infrastructure.Importing;

/// <summary>Imports one uploaded file and records the outcome on its job.</summary>
public class ImportProcessor(
    AppDbContext db, SalesRecordWriter writer, ImportFileStore files, DatabaseRetry retry,
    IOptions<ImportOptions> options, ILogger<ImportProcessor> logger)
{
    private const int MaxRawDataLength = 4000;

    /// <summary>
    /// Runs a job, or continues one that was interrupted. If the API is stopping or the database stays
    /// unavailable, this throws and leaves the job Running so that it can be continued later.
    /// </summary>
    public async Task RunAsync(Guid jobId, CancellationToken cancellationToken)
    {
        try
        {
            await ImportFileAsync(jobId, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && !TransientErrors.IsTransient(exception))
        {
            logger.LogError(exception, "Import {JobId} failed", jobId);
            var reason = exception switch
            {
                InvalidImportException => exception.Message,
                FileNotFoundException or DirectoryNotFoundException => "The uploaded file is no longer available.",
                _ => "The import stopped because of an unexpected error."
            };
            await UpdateRunningJobAsync(jobId, job => job.Fail(reason), cancellationToken);
        }

        files.Delete(jobId);
    }

    private async Task ImportFileAsync(Guid jobId, CancellationToken cancellationToken)
    {
        if (await StartAsync(jobId, cancellationToken) is not { } rowsDone)
            return; // cancelled before it started

        await using var file = files.OpenRead(jobId);
        var batches = SalesCsvReader.ReadAsync(file, cancellationToken)
            .Skip(checked((int)rowsDone))
            .Chunk(options.Value.BatchSize);

        await foreach (var batch in batches.WithCancellation(cancellationToken))
        {
            if (!await SaveBatchAsync(jobId, rowsDone, batch, cancellationToken))
            {
                logger.LogInformation("Import {JobId} was cancelled after row {Rows}", jobId, rowsDone);
                return;
            }

            rowsDone += batch.Length;
        }

        await UpdateRunningJobAsync(jobId, job => job.Complete(), cancellationToken);
    }

    /// <returns>How many rows are already done, or null if the job is no longer active.</returns>
    private Task<long?> StartAsync(Guid jobId, CancellationToken cancellationToken) =>
        WithLockedJobAsync<long?>(jobId, job =>
        {
            if (job.Status == ImportStatus.Pending)
                job.Start();
            else if (job.Status == ImportStatus.Running)
                logger.LogInformation("Continuing import {JobId} after row {Rows}", jobId, job.TotalRows);
            else
                return Task.FromResult<long?>(null);

            return Task.FromResult<long?>(job.TotalRows);
        }, cancellationToken);

    private Task UpdateRunningJobAsync(Guid jobId, Action<ImportJob> update, CancellationToken cancellationToken) =>
        WithLockedJobAsync(jobId, job =>
        {
            if (job.FinishedAt is null) // it may have been cancelled, or updated by an earlier attempt
                update(job);
            return Task.FromResult(true);
        }, cancellationToken);

    /// <param name="rowsBefore">Rows read before this batch.</param>
    /// <returns>False if the job was cancelled.</returns>
    private Task<bool> SaveBatchAsync(Guid jobId, long rowsBefore, SalesCsvRow[] rows, CancellationToken cancellationToken)
    {
        var invalid = new List<(SalesCsvRow Row, string Reason)>();
        var valid = new List<(SalesCsvRow Row, SalesRecord Record)>(rows.Length);
        foreach (var row in rows)
        {
            var (record, problems) = SalesRowValidator.Validate(row, jobId);
            if (record is null)
                invalid.Add((row, string.Join("; ", problems)));
            else
                valid.Add((row, record));
        }

        return WithLockedJobAsync(jobId, async job =>
        {
            if (job.Status != ImportStatus.Running)
                return false;

            // An earlier attempt was saved, but the connection dropped before we heard about it.
            if (job.TotalRows >= rowsBefore + rows.Length)
                return true;

            var results = await writer.SaveAsync(jobId, valid.ConvertAll(v => v.Record), cancellationToken);
            var repeated = valid
                .Where((_, i) => results[i] == SaveResult.RepeatedInFile)
                .Select(v => (v.Row, Reason: "This order and product appear earlier in the file"));
            var errors = invalid.Concat(repeated).Select(e => NewError(jobId, e.Row, e.Reason)).ToList();

            db.ImportErrors.AddRange(errors);
            job.TotalRows += rows.Length;
            job.SavedRows += results.Count(r => r == SaveResult.Saved);
            job.SkippedRows += results.Count(r => r == SaveResult.AlreadyImported);
            job.FailedRows += errors.Count;
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Runs work in one transaction with the job's row locked, and repeats it after a temporary database
    /// problem. The job is read again on every attempt, so the work always sees what was really saved.
    /// </summary>
    private async Task<T> WithLockedJobAsync<T>(Guid jobId, Func<ImportJob, Task<T>> work, CancellationToken cancellationToken) =>
        await retry.ExecuteAsync(async token =>
        {
            // Also keeps memory flat: entities from the previous batch are forgotten.
            db.ChangeTracker.Clear();

            await using var transaction = await db.Database.BeginTransactionAsync(token);
            var job = await db.LoadForUpdateAsync(jobId, token)
                ?? throw new InvalidOperationException($"Import job {jobId} does not exist.");
            var result = await work(job);
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return result;
        }, cancellationToken);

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
