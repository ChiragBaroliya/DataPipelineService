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
    string? CustomerEmail)
{
    /// <summary>The row exactly as it appears in the file.</summary>
    public string RawData { get; init; } = "";

    /// <summary>Set when the row's layout is broken, so its fields cannot be trusted.</summary>
    public string? FormatProblem { get; init; }
}
