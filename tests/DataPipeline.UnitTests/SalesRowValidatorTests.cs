using DataPipeline.Infrastructure.Importing;

namespace DataPipeline.UnitTests;

public class SalesRowValidatorTests
{
    private static readonly SalesCsvRow Valid = new(2, "O1", "S1", "Mouse", "3", "9.99", "2026-01-31", "");

    [Fact]
    public void Converts_a_valid_row()
    {
        var (record, problems) = SalesRowValidator.Validate(Valid, Guid.NewGuid());

        Assert.Empty(problems);
        Assert.NotNull(record);
        Assert.Equal(3, record.Quantity);
        Assert.Equal(9.99m, record.UnitPrice);
        Assert.Equal(new DateOnly(2026, 1, 31), record.SaleDate);
        Assert.Null(record.CustomerEmail);
    }

    public static TheoryData<SalesCsvRow, string> BadRows => new()
    {
        { Valid with { OrderNumber = "" }, "OrderNumber is required" },
        { Valid with { ProductSku = null }, "ProductSku is required" },
        { Valid with { OrderNumber = new string('x', 51) }, "OrderNumber is longer than 50 characters" },
        { Valid with { ProductName = "a\0b" }, "ProductName contains an invalid character" },
        { Valid with { Quantity = "" }, "Quantity is required" },
        { Valid with { Quantity = "1.5" }, "Quantity must be a whole number" },
        { Valid with { Quantity = "99999999999" }, "Quantity must be a whole number" },
        { Valid with { Quantity = "0" }, "Quantity must be more than 0" },
        { Valid with { UnitPrice = "abc" }, "UnitPrice must be a number" },
        { Valid with { UnitPrice = "-1" }, "UnitPrice is out of range" },
        { Valid with { UnitPrice = "10000000000000000" }, "UnitPrice is out of range" },
        { Valid with { UnitPrice = "1.999" }, "UnitPrice can have at most 2 decimal places" },
        { Valid with { SaleDate = "31/01/2026" }, "SaleDate must be a real date like 2026-01-31" },
        { Valid with { SaleDate = "2026-02-30" }, "SaleDate must be a real date like 2026-01-31" },
        { Valid with { CustomerEmail = "not-an-email" }, "CustomerEmail is not a valid email address" }
    };

    [Theory]
    [MemberData(nameof(BadRows))]
    public void Explains_what_is_wrong(SalesCsvRow row, string problem)
    {
        var (record, problems) = SalesRowValidator.Validate(row, Guid.NewGuid());

        Assert.Null(record);
        Assert.Equal([problem], problems);
    }

    [Fact]
    public void Reports_every_problem_in_the_row()
    {
        var (_, problems) = SalesRowValidator.Validate(Valid with { OrderNumber = "", Quantity = "x", SaleDate = "" }, Guid.NewGuid());

        Assert.Equal(["OrderNumber is required", "Quantity must be a whole number", "SaleDate is required"], problems);
    }
}
