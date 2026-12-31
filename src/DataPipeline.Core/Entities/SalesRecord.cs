namespace DataPipeline.Core.Entities;

/// <summary>One imported sales line. OrderNumber + ProductSku is unique.</summary>
public class SalesRecord
{
    public const int OrderNumberMaxLength = 50;
    public const int ProductSkuMaxLength = 50;
    public const int ProductNameMaxLength = 200;
    public const int CustomerEmailMaxLength = 254;

    public long Id { get; private set; }
    public Guid ImportJobId { get; init; }
    public required string OrderNumber { get; init; }
    public required string ProductSku { get; init; }
    public required string ProductName { get; init; }
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public DateOnly SaleDate { get; init; }
    public string? CustomerEmail { get; init; }
}
