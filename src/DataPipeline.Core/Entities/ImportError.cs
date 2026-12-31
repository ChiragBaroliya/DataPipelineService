namespace DataPipeline.Core.Entities;

/// <summary>A row that could not be imported, and why.</summary>
public class ImportError
{
    public long Id { get; private set; }
    public Guid ImportJobId { get; init; }
    public long RowNumber { get; init; }
    public required string Reason { get; init; }
    public string? RawData { get; init; }
}
