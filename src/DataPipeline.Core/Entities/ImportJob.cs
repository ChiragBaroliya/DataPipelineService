namespace DataPipeline.Core.Entities;

public class ImportJob
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public required string FileName { get; init; }
    public ImportStatus Status { get; private set; } = ImportStatus.Pending;

    /// <summary>Rows read so far. An interrupted job continues after this many.</summary>
    public long TotalRows { get; set; }
    public long SavedRows { get; set; }
    public long FailedRows { get; set; }

    /// <summary>Rows already stored by an earlier import.</summary>
    public long SkippedRows { get; set; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>Why the whole job failed. Row-level problems go to <see cref="ImportError"/>.</summary>
    public string? FailureReason { get; private set; }

    public void Start()
    {
        Require(Status == ImportStatus.Pending, ImportStatus.Running);
        Status = ImportStatus.Running;
        StartedAt = DateTimeOffset.UtcNow;
    }

    public void Complete()
    {
        Require(Status == ImportStatus.Running, ImportStatus.Completed);
        Finish(ImportStatus.Completed);
    }

    public void Fail(string reason)
    {
        Require(Status is ImportStatus.Pending or ImportStatus.Running, ImportStatus.Failed);
        FailureReason = reason;
        Finish(ImportStatus.Failed);
    }

    public void Cancel()
    {
        Require(Status is ImportStatus.Pending or ImportStatus.Running, ImportStatus.Cancelled);
        Finish(ImportStatus.Cancelled);
    }

    private void Finish(ImportStatus status)
    {
        Status = status;
        FinishedAt = DateTimeOffset.UtcNow;
    }

    private void Require(bool allowed, ImportStatus target)
    {
        if (!allowed)
            throw new InvalidOperationException($"Cannot change import job from {Status} to {target}.");
    }
}
