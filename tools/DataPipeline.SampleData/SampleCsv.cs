using System.Globalization;

namespace DataPipeline.SampleData;

public static class SampleCsv
{
    public const string Header = "OrderNumber,ProductSku,ProductName,Quantity,UnitPrice,SaleDate,CustomerEmail";

    private static readonly string[] Products = ["Keyboard", "Mouse", "\"Monitor, 27 inch\"", "Headset", "Webcam"];

    /// <summary>Writes made-up sales. The same seed always gives the same file.</summary>
    /// <returns>How many of the rows are deliberately bad.</returns>
    public static async Task<int> WriteAsync(TextWriter writer, int rows, double badPercent = 0, int seed = 1)
    {
        var random = new Random(seed);
        var badRows = 0;

        await writer.WriteLineAsync(Header);
        for (var i = 1; i <= rows; i++)
        {
            var product = random.Next(Products.Length);
            var order = $"ORD-{i:D9}";
            var quantity = random.Next(1, 20).ToString(CultureInfo.InvariantCulture);
            var price = (random.Next(100, 100_000) / 100m).ToString("F2", CultureInfo.InvariantCulture);
            var date = new DateOnly(2025, 1, 1).AddDays(random.Next(365)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            if (random.NextDouble() * 100 < badPercent)
            {
                badRows++;
                switch (random.Next(4))
                {
                    case 0: order = ""; break;
                    case 1: quantity = "-1"; break;
                    case 2: price = "abc"; break;
                    default: date = "2025-13-45"; break;
                }
            }

            await writer.WriteLineAsync(
                $"{order},SKU-{product + 1:D3},{Products[product]},{quantity},{price},{date},customer{random.Next(10_000)}@example.com");
        }

        return badRows;
    }
}
