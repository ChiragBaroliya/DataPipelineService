namespace DataPipeline.Api.Imports;

public record ImportErrorsPage(IReadOnlyList<ImportErrorResponse> Items, int Page, int PageSize, long TotalCount);

public record ImportErrorResponse(long RowNumber, string Reason, string? RawData);
