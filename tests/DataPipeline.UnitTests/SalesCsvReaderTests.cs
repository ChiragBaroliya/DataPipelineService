using System.Text;
using DataPipeline.Infrastructure.Importing;

namespace DataPipeline.UnitTests;

public class SalesCsvReaderTests
{
    private const string Header = "OrderNumber,ProductSku,ProductName,Quantity,UnitPrice,SaleDate,CustomerEmail\n";

    private static ValueTask<List<SalesCsvRow>> ReadAsync(string csv) =>
        SalesCsvReader.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(csv))).ToListAsync();

    [Fact]
    public async Task Reads_quoted_fields_and_numbers_rows_from_the_header()
    {
        var rows = await ReadAsync(Header + "O1,S1,\"Monitor, 27 inch\",2,9.99,2026-01-31,a@example.com\nO2,S1,Mouse,1,5,2026-02-01,\n");

        Assert.Equal([2, 3], rows.Select(r => r.RowNumber));
        Assert.Equal("Monitor, 27 inch", rows[0].ProductName);
    }

    [Fact]
    public async Task Accepts_columns_in_any_order_and_case()
    {
        var rows = await ReadAsync("productsku,ORDERNUMBER,ProductName,Quantity,UnitPrice,SaleDate,CustomerEmail\nS1,O1,Mouse,1,5,2026-01-01,\n");

        Assert.Equal("O1", rows.Single().OrderNumber);
        Assert.Equal("S1", rows.Single().ProductSku);
    }

    [Fact]
    public async Task Names_the_missing_columns()
    {
        var error = await Assert.ThrowsAsync<InvalidImportException>(() => ReadAsync("OrderNumber,ProductSku\nO1,S1\n").AsTask());

        Assert.Contains("ProductName, Quantity", error.Message);
    }

    [Fact]
    public Task Rejects_an_empty_file() =>
        Assert.ThrowsAsync<InvalidImportException>(() => ReadAsync("").AsTask());

    [Fact]
    public Task Rejects_a_quote_that_never_closes() =>
        Assert.ThrowsAsync<InvalidImportException>(() => ReadAsync(Header + "O1,S1,\"" + new string('x', 300_000)).AsTask());

    [Fact]
    public async Task Does_not_read_the_whole_file_to_return_the_first_row()
    {
        var csv = Header + string.Concat(Enumerable.Repeat("O1,S1,Mouse,1,5,2026-01-01,\n", 100_000));
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));

        await foreach (var _ in SalesCsvReader.ReadAsync(stream))
        {
            Assert.True(stream.Position < stream.Length / 10);
            break;
        }
    }

    [Fact]
    public async Task Flags_broken_rows_and_carries_on()
    {
        var rows = await ReadAsync(Header
            + "O1,S1,Mouse,1,5,2026-01-01\n"
            + "O2,S1,Mon\"itor,1,5,2026-01-01,\n"
            + "O3,S1,Mouse,1,5,2026-01-01,\n");

        Assert.Equal("Expected 7 columns but found 6", rows[0].FormatProblem);
        Assert.Equal("The row has misplaced quotes", rows[1].FormatProblem);
        Assert.Null(rows[2].FormatProblem);
        Assert.Equal("O1,S1,Mouse,1,5,2026-01-01", rows[0].RawData);
    }

    [Fact]
    public async Task Row_numbers_count_blank_lines()
    {
        var rows = await ReadAsync(Header + "O1,S1,Mouse,1,5,2026-01-01,\n\nO2,S1,Mouse,1,5,2026-01-01,\n");

        Assert.Equal([2, 4], rows.Select(r => r.RowNumber));
    }
}
