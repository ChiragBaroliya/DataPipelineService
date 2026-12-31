using DataPipeline.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;

namespace DataPipeline.Infrastructure.Importing;

/// <summary>Runs database work again when it fails for a temporary reason.</summary>
public class DatabaseRetry(IOptions<ImportOptions> options, ILogger<DatabaseRetry> logger)
{
    private readonly ResiliencePipeline _pipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = args => ValueTask.FromResult(TransientErrors.IsTransient(args.Outcome.Exception)),
            MaxRetryAttempts = options.Value.MaxRetries,
            Delay = options.Value.RetryDelay,
            MaxDelay = TimeSpan.FromSeconds(15),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            OnRetry = args =>
            {
                logger.LogWarning("Database problem, retry {Attempt} in {Delay}: {Error}",
                    args.AttemptNumber + 1, args.RetryDelay, args.Outcome.Exception?.GetBaseException().Message);
                return ValueTask.CompletedTask;
            }
        })
        .Build();

    /// <param name="work">May run more than once, so it must be safe to repeat.</param>
    public ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken) =>
        _pipeline.ExecuteAsync(work, cancellationToken);
}
