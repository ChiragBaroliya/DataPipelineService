namespace DataPipeline.Infrastructure.Importing;

/// <summary>One CSV row as text, before any checks. The header is row 1.</summary>
public record SalesCsvRow(
    long RowNumber,
    string? OrderNumber,
    string? ProductSku,
    string? ProductName,
    string? Quantity,
    string? UnitPrice,
    string? SaleDate,
    string? CustomerEmail);
