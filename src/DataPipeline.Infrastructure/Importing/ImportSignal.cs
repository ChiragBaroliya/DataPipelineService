namespace DataPipeline.Infrastructure.Importing;

/// <summary>Wakes the worker as soon as a job is added, so it does not wait for its next check.</summary>
public class ImportSignal
{
    private readonly SemaphoreSlim _semaphore = new(0);

    public void Notify() => _semaphore.Release();

    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _semaphore.WaitAsync(timeout, cancellationToken);
}
