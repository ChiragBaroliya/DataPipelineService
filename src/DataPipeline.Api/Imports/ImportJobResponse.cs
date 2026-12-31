using DataPipeline.Core.Entities;

namespace DataPipeline.Api.Imports;

public record ImportJobResponse(
    Guid Id,
    string FileName,
    string Status,
    long TotalRows,
    long SavedRows,
    long FailedRows,
    long SkippedRows,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? FailureReason)
{
    public static ImportJobResponse From(ImportJob job) => new(
        job.Id, job.FileName, job.Status.ToString(), job.TotalRows, job.SavedRows, job.FailedRows, job.SkippedRows,
        job.CreatedAt, job.StartedAt, job.FinishedAt, job.FailureReason);
}
