using DataPipeline.Core.Entities;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DataPipeline.Infrastructure.Importing;

/// <summary>
/// Runs imports one at a time, oldest first. The ImportJobs table is the queue, so jobs survive a restart.
/// Only one copy of the API may run against a database: this worker treats any Running job as its own.
/// </summary>
public class ImportWorker(IServiceScopeFactory scopes, ImportSignal signal, ILogger<ImportWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await RunNextAsync(stoppingToken))
                    await signal.WaitAsync(CheckInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // Most likely the database is down. The job is still in the table, so try again later.
                logger.LogError(exception, "The import worker hit an error and will try again");
                await Task.Delay(CheckInterval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <returns>False when there is nothing to do.</returns>
    private async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Nothing is running at this point, so a Running job was interrupted. Finish it first.
        var jobId = await db.ImportJobs
            .Where(j => j.Status == ImportStatus.Running || j.Status == ImportStatus.Pending)
            .OrderBy(j => j.Status == ImportStatus.Running ? 0 : 1).ThenBy(j => j.CreatedAt)
            .Select(j => (Guid?)j.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (jobId is null)
            return false;

        await scope.ServiceProvider.GetRequiredService<ImportProcessor>().RunAsync(jobId.Value, cancellationToken);
        return true;
    }
}
