namespace DataPipeline.Api.Imports;

public record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount);
