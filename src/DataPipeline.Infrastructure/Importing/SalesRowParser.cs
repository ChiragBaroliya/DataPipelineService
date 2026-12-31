using System.Globalization;
using DataPipeline.Core.Entities;

namespace DataPipeline.Infrastructure.Importing;

public static class SalesRowParser
{
    public static SalesRecord Parse(SalesCsvRow row, Guid jobId)
    {
        return new SalesRecord
        {
            ImportJobId = jobId,
            OrderNumber = Required(row.OrderNumber, nameof(row.OrderNumber)),
            ProductSku = Required(row.ProductSku, nameof(row.ProductSku)),
            ProductName = Required(row.ProductName, nameof(row.ProductName)),
            Quantity = int.TryParse(row.Quantity, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var quantity)
                ? quantity : throw Invalid("Quantity must be a whole number"),
            UnitPrice = decimal.TryParse(row.UnitPrice, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var price)
                ? price : throw Invalid("UnitPrice must be a number"),
            SaleDate = DateOnly.TryParseExact(row.SaleDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date : throw Invalid("SaleDate must be a date like 2026-01-31"),
            CustomerEmail = string.IsNullOrEmpty(row.CustomerEmail) ? null : row.CustomerEmail
        };

        string Required(string? value, string name) =>
            string.IsNullOrEmpty(value) ? throw Invalid($"{name} is required") : value;

        InvalidImportException Invalid(string reason) => new($"Row {row.RowNumber}: {reason}.");
    }
}
