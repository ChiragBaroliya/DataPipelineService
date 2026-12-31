using DataPipeline.Infrastructure.Importing;

namespace DataPipeline.UnitTests;

public class SalesRowParserTests
{
    private static readonly SalesCsvRow Valid = new(2, "O1", "S1", "Mouse", "3", "9.99", "2026-01-31", "");

    [Fact]
    public void Converts_a_valid_row()
    {
        var record = SalesRowParser.Parse(Valid, Guid.NewGuid());

        Assert.Equal(3, record.Quantity);
        Assert.Equal(9.99m, record.UnitPrice);
        Assert.Equal(new DateOnly(2026, 1, 31), record.SaleDate);
        Assert.Null(record.CustomerEmail);
    }

    public static TheoryData<SalesCsvRow, string> BadRows => new()
    {
        { Valid with { OrderNumber = "" }, "Row 2: OrderNumber is required." },
        { Valid with { Quantity = "1.5" }, "Row 2: Quantity must be a whole number." },
        { Valid with { UnitPrice = "abc" }, "Row 2: UnitPrice must be a number." },
        { Valid with { SaleDate = "31/01/2026" }, "Row 2: SaleDate must be a date like 2026-01-31." }
    };

    [Theory]
    [MemberData(nameof(BadRows))]
    public void Explains_what_is_wrong(SalesCsvRow row, string message)
    {
        var error = Assert.Throws<InvalidImportException>(() => SalesRowParser.Parse(row, Guid.NewGuid()));

        Assert.Equal(message, error.Message);
    }
}
