using System.Globalization;
using System.Net.Mail;
using DataPipeline.Core.Entities;

namespace DataPipeline.Infrastructure.Importing;

public static class SalesRowValidator
{
    private const decimal MaxUnitPrice = 9_999_999_999_999_999.99m; // what numeric(18,2) can hold

    /// <summary>Checks a row and converts it.</summary>
    /// <returns>The record, or every problem found if the row is not valid.</returns>
    public static (SalesRecord? Record, IReadOnlyList<string> Problems) Validate(SalesCsvRow row, Guid jobId)
    {
        if (row.FormatProblem is not null)
            return (null, [row.FormatProblem]);

        var problems = new List<string>();

        CheckText(row.OrderNumber, "OrderNumber", SalesRecord.OrderNumberMaxLength);
        CheckText(row.ProductSku, "ProductSku", SalesRecord.ProductSkuMaxLength);
        CheckText(row.ProductName, "ProductName", SalesRecord.ProductNameMaxLength);
        CheckText(row.CustomerEmail, "CustomerEmail", SalesRecord.CustomerEmailMaxLength, required: false);
        if (!string.IsNullOrEmpty(row.CustomerEmail)
            && !(MailAddress.TryCreate(row.CustomerEmail, out var address) && address.Address == row.CustomerEmail))
            problems.Add("CustomerEmail is not a valid email address");

        var quantity = 0;
        if (HasValue(row.Quantity, "Quantity"))
        {
            if (!int.TryParse(row.Quantity, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out quantity))
                problems.Add("Quantity must be a whole number");
            else if (quantity <= 0)
                problems.Add("Quantity must be more than 0");
        }

        var price = 0m;
        if (HasValue(row.UnitPrice, "UnitPrice"))
        {
            if (!decimal.TryParse(row.UnitPrice, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out price))
                problems.Add("UnitPrice must be a number");
            else if (price is < 0 or > MaxUnitPrice)
                problems.Add("UnitPrice is out of range");
            else if (decimal.Round(price, 2) != price)
                problems.Add("UnitPrice can have at most 2 decimal places");
        }

        var date = default(DateOnly);
        if (HasValue(row.SaleDate, "SaleDate")
            && !DateOnly.TryParseExact(row.SaleDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            problems.Add("SaleDate must be a real date like 2026-01-31");

        if (problems.Count > 0)
            return (null, problems);

        return (new SalesRecord
        {
            ImportJobId = jobId,
            OrderNumber = row.OrderNumber!,
            ProductSku = row.ProductSku!,
            ProductName = row.ProductName!,
            Quantity = quantity,
            UnitPrice = price,
            SaleDate = date,
            CustomerEmail = string.IsNullOrEmpty(row.CustomerEmail) ? null : row.CustomerEmail
        }, problems);

        bool HasValue(string? value, string name)
        {
            if (!string.IsNullOrEmpty(value))
                return true;
            problems.Add($"{name} is required");
            return false;
        }

        void CheckText(string? value, string name, int maxLength, bool required = true)
        {
            if (string.IsNullOrEmpty(value))
            {
                if (required)
                    problems.Add($"{name} is required");
                return;
            }

            if (value.Length > maxLength)
                problems.Add($"{name} is longer than {maxLength} characters");
            if (value.Contains('\0')) // PostgreSQL cannot store it
                problems.Add($"{name} contains an invalid character");
        }
    }
}
