namespace DataPipeline.Api.Imports;

public record ImportErrorResponse(long RowNumber, string Reason, string? RawData);
