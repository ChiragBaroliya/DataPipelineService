using DataPipeline.Core.Entities;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace DataPipeline.Infrastructure.Importing;

/// <summary>Imports one uploaded file and records the outcome on its job.</summary>
public class ImportProcessor(
    AppDbContext db, ImportFileStore files, IOptions<ImportOptions> options, ILogger<ImportProcessor> logger)
{
    public async Task<ImportJob> RunAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.ImportJobs.SingleAsync(j => j.Id == jobId, cancellationToken);
        job.Start();
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            await SaveRowsAsync(job, cancellationToken);
            job.Complete();
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Import {JobId} failed", jobId);

            // Reload, so the counts match what was really saved.
            db.ChangeTracker.Clear();
            job = await db.ImportJobs.SingleAsync(j => j.Id == jobId, cancellationToken);
            job.Fail(DescribeFailure(exception));
            await db.SaveChangesAsync(cancellationToken);
        }

        files.Delete(jobId);
        return job;
    }

    private async Task SaveRowsAsync(ImportJob job, CancellationToken cancellationToken)
    {
        await using var file = files.OpenRead(job.Id);

        var batches = SalesCsvReader.ReadAsync(file, cancellationToken)
            .Select(row => SalesRowParser.Parse(row, job.Id))
            .Chunk(options.Value.BatchSize);

        await foreach (var batch in batches.WithCancellation(cancellationToken))
        {
            // Rows and counts are saved together, so progress is never ahead of the data.
            db.Records.AddRange(batch);
            job.TotalRows += batch.Length;
            job.SavedRows += batch.Length;
            await db.SaveChangesAsync(cancellationToken);

            // Forget saved rows; otherwise memory grows with the file.
            db.ChangeTracker.Clear();
            db.Attach(job);
        }
    }

    private static string DescribeFailure(Exception exception) => exception switch
    {
        InvalidImportException => exception.Message,
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
            "The file contains a sale that is repeated or already imported.",
        _ => "The import stopped because of an unexpected error."
    };
}
