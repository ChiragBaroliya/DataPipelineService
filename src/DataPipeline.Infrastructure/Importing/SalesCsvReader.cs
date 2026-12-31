using System.Globalization;
using System.Runtime.CompilerServices;
using CsvHelper;
using CsvHelper.Configuration;

namespace DataPipeline.Infrastructure.Importing;

/// <summary>Reads sales rows one at a time, so memory use does not depend on file size.</summary>
public static class SalesCsvReader
{
    private static readonly string[] Columns =
        ["OrderNumber", "ProductSku", "ProductName", "Quantity", "UnitPrice", "SaleDate", "CustomerEmail"];

    public static async IAsyncEnumerable<SalesCsvRow> ReadAsync(
        Stream stream, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var badQuotes = false;
        using var csv = new CsvReader(new StreamReader(stream), new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            TrimOptions = TrimOptions.Trim,
            MissingFieldFound = null,
            BadDataFound = _ => badQuotes = true, // raised while a field is read
            MaxFieldSize = 100_000 // an unclosed quote must not pull the whole file into memory
        });

        if (!await ReadNextAsync(csv))
            throw new InvalidImportException("The file is empty.");

        csv.ReadHeader();
        var header = csv.HeaderRecord!;
        var positions = Columns
            .Select(column => Array.FindIndex(header, h => h.Trim().Equals(column, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        var missing = Columns.Where((_, i) => positions[i] < 0).ToArray();
        if (missing.Length > 0)
            throw new InvalidImportException($"The file is missing these columns: {string.Join(", ", missing)}.");

        while (await ReadNextAsync(csv))
        {
            cancellationToken.ThrowIfCancellationRequested();

            badQuotes = false;
            var row = new SalesCsvRow(csv.Parser.Row, Field(0), Field(1), Field(2), Field(3), Field(4), Field(5), Field(6))
            {
                RawData = csv.Parser.RawRecord.TrimEnd('\r', '\n')
            };

            if (badQuotes)
                row = row with { FormatProblem = "The row has misplaced quotes" };
            else if (csv.Parser.Count != header.Length)
                row = row with { FormatProblem = $"Expected {header.Length} columns but found {csv.Parser.Count}" };

            yield return row;
        }

        string? Field(int column) => csv.GetField(positions[column]);
    }

    private static async Task<bool> ReadNextAsync(CsvReader csv)
    {
        try
        {
            return await csv.ReadAsync();
        }
        catch (CsvHelperException)
        {
            // The next row cannot be found from here, so the import has to stop.
            // CsvHelper's own message can contain the row's data, so it is not passed on.
            throw new InvalidImportException($"The file cannot be read past row {csv.Parser.Row}. Check for a quote that is never closed.");
        }
    }
}
