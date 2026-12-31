using DataPipeline.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace DataPipeline.Infrastructure.Persistence;

public static class ImportJobQueries
{
    /// <summary>
    /// Loads a job and locks its row until the transaction ends, so that saving a batch and cancelling
    /// the job cannot overlap.
    /// </summary>
    public static async Task<ImportJob?> LoadForUpdateAsync(
        this AppDbContext db, Guid jobId, CancellationToken cancellationToken)
    {
        var jobs = await db.ImportJobs
            .FromSql($"""SELECT * FROM "ImportJobs" WHERE "Id" = {jobId} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        return jobs.SingleOrDefault();
    }
}
