using DataPipeline.Core.Entities;

namespace DataPipeline.UnitTests;

public class ImportJobTests
{
    private static ImportJob NewJob() => new() { FileName = "sales.csv" };

    [Fact]
    public void New_job_is_pending()
    {
        var job = NewJob();

        Assert.Equal(ImportStatus.Pending, job.Status);
        Assert.NotEqual(Guid.Empty, job.Id);
        Assert.Null(job.StartedAt);
    }

    [Fact]
    public void Job_runs_to_completion()
    {
        var job = NewJob();

        job.Start();
        Assert.Equal(ImportStatus.Running, job.Status);
        Assert.NotNull(job.StartedAt);

        job.Complete();
        Assert.Equal(ImportStatus.Completed, job.Status);
        Assert.NotNull(job.FinishedAt);
    }

    [Fact]
    public void Failed_job_keeps_the_reason()
    {
        var job = NewJob();
        job.Start();

        job.Fail("Database unavailable");

        Assert.Equal(ImportStatus.Failed, job.Status);
        Assert.Equal("Database unavailable", job.FailureReason);
    }

    [Fact]
    public void Pending_job_can_be_cancelled_but_not_completed()
    {
        var job = NewJob();

        Assert.Throws<InvalidOperationException>(job.Complete);
        job.Cancel();

        Assert.Equal(ImportStatus.Cancelled, job.Status);
    }

    [Fact]
    public void Finished_job_cannot_change()
    {
        var job = NewJob();
        job.Start();
        job.Complete();

        Assert.Throws<InvalidOperationException>(job.Start);
        Assert.Throws<InvalidOperationException>(job.Cancel);
        Assert.Throws<InvalidOperationException>(() => job.Fail("late"));
    }
}
