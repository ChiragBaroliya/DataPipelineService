using System.Net;
using System.Net.Http.Json;
using System.Text;
using DataPipeline.Api.Imports;
using DataPipeline.SampleData;
using Microsoft.EntityFrameworkCore;

namespace DataPipeline.IntegrationTests;

[Collection(ApiCollection.Name)]
public class UploadTests(ApiFixture api) : IAsyncLifetime
{
    public Task InitializeAsync() => api.ResetAsync();

    public async Task DisposeAsync()
    {
        // No test may leave an uploaded file behind. The file goes just after the job is marked finished.
        for (var i = 0; i < 50 && StoredFiles().Length > 0; i++)
            await Task.Delay(100);
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task Saves_every_row_of_a_10000_row_file()
    {
        var job = await ImportAsync(await SampleAsync(10_000));

        Assert.Equal("Completed", job.Status);
        Assert.Equal(10_000, job.TotalRows);
        Assert.Equal(10_000, job.SavedRows);
        await api.WithDbAsync(async db => Assert.Equal(10_000, await db.Records.CountAsync(r => r.ImportJobId == job.Id)));
    }

    [Fact]
    public async Task Saves_a_last_batch_that_is_not_full()
    {
        var job = await ImportAsync(await SampleAsync(1_001));

        Assert.Equal(1_001, job.SavedRows);
        await api.WithDbAsync(async db => Assert.Equal(1_001, await db.Records.CountAsync()));
    }

    [Fact]
    public async Task Saves_good_rows_and_reports_every_bad_one()
    {
        var writer = new StringWriter { NewLine = "\n" };
        var badRows = await SampleCsv.WriteAsync(writer, 3_000, badPercent: 10);

        var job = await ImportAsync(writer.ToString());

        Assert.True(badRows > 0);
        Assert.Equal("Completed", job.Status);
        Assert.Equal((3_000, 3_000 - badRows, badRows, 0), (job.TotalRows, job.SavedRows, job.FailedRows, job.SkippedRows));
        await api.WithDbAsync(async db =>
        {
            Assert.Equal(3_000 - badRows, await db.Records.CountAsync());
            Assert.Equal(badRows, await db.ImportErrors.CountAsync(e => e.ImportJobId == job.Id));
        });
    }

    [Fact]
    public async Task Importing_the_same_file_twice_skips_every_row()
    {
        var csv = await SampleAsync(1_500);
        await ImportAsync(csv);

        var second = await ImportAsync(csv);

        Assert.Equal("Completed", second.Status);
        Assert.Equal((1_500, 0, 0, 1_500), (second.TotalRows, second.SavedRows, second.FailedRows, second.SkippedRows));
        await api.WithDbAsync(async db => Assert.Equal(1_500, await db.Records.CountAsync()));
    }

    [Fact]
    public async Task Repeats_are_errors_within_a_batch_and_across_batches()
    {
        // Rows 2-1501 are good. Row 1502 repeats a row from the first batch, row 1504 repeats row 1503.
        var job = await ImportAsync(await SampleAsync(1_500)
            + "ORD-000000001,SKU-001,Mouse,1,5,2026-01-01,\n".Replace("SKU-001", await FirstSkuAsync())
            + "NEW,S1,Mouse,1,5,2026-01-01,\n"
            + "NEW,S1,Mouse,1,5,2026-01-01,\n");

        Assert.Equal((1_503, 1_501, 2, 0), (job.TotalRows, job.SavedRows, job.FailedRows, job.SkippedRows));
        var errors = await GetErrorsAsync(job.Id);
        Assert.Equal([1502, 1504], errors.Items.Select(e => e.RowNumber));
        Assert.All(errors.Items, e => Assert.Equal("This order and product appear earlier in the file", e.Reason));
    }

    [Fact]
    public async Task Missing_columns_fail_the_job_with_a_reason()
    {
        var job = await ImportAsync("OrderNumber,ProductSku\nO1,S1\n");

        Assert.Equal("Failed", job.Status);
        Assert.StartsWith("The file is missing these columns: ProductName", job.FailureReason);
    }

    [Fact]
    public async Task Errors_are_paged_in_row_order()
    {
        var job = await ImportAsync(SampleCsv.Header + "\n" + string.Concat(Enumerable.Range(1, 5).Select(i => $"O{i},S1,Mouse,x,5,2026-01-01,\n")));

        var page = await GetErrorsAsync(job.Id, "?page=2&pageSize=2");

        Assert.Equal(5, page.TotalCount);
        Assert.Equal([4, 5], page.Items.Select(e => e.RowNumber));
        Assert.Equal("Quantity must be a whole number", page.Items[0].Reason);
        Assert.Equal("O3,S1,Mouse,x,5,2026-01-01,", page.Items[0].RawData);
    }

    [Theory]
    [InlineData("?page=0", HttpStatusCode.BadRequest)]
    [InlineData("?pageSize=201", HttpStatusCode.BadRequest)]
    [InlineData("?page=2147483647&pageSize=200", HttpStatusCode.BadRequest)]
    [InlineData("", HttpStatusCode.NotFound)]
    public async Task Errors_endpoint_rejects_bad_requests(string query, HttpStatusCode expected)
    {
        var response = await api.CreateClient().GetAsync($"/api/imports/{Guid.NewGuid()}/errors{query}");

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("sales.txt", "content")]
    [InlineData("sales.csv", "")]
    public async Task Rejects_an_unusable_upload_without_creating_a_job(string fileName, string content)
    {
        var response = await UploadAsync(content, fileName);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await api.WithDbAsync(async db => Assert.Equal(0, await db.ImportJobs.CountAsync()));
    }

    [Fact]
    public async Task Rejects_a_form_without_a_file()
    {
        using var form = new MultipartFormDataContent { { new StringContent("hello"), "note" } };

        var response = await api.CreateClient().PostAsync("/api/imports", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Rejects_an_upload_that_is_cut_off()
    {
        var body = new StringContent("--x\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.csv\"\r\n\r\nOrderNumber");
        body.Headers.Remove("Content-Type");
        body.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=x");

        var response = await api.CreateClient().PostAsync("/api/imports", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private string[] StoredFiles() => Directory.Exists(api.StoragePath) ? Directory.GetFiles(api.StoragePath) : [];

    private static async Task<string> SampleAsync(int rows)
    {
        var writer = new StringWriter { NewLine = "\n" };
        await SampleCsv.WriteAsync(writer, rows);
        return writer.ToString();
    }

    private static async Task<string> FirstSkuAsync() => (await SampleAsync(1)).Split('\n')[1].Split(',')[1];

    private async Task<PagedResponse<ImportErrorResponse>> GetErrorsAsync(Guid jobId, string query = "") =>
        (await api.CreateClient().GetFromJsonAsync<PagedResponse<ImportErrorResponse>>($"/api/imports/{jobId}/errors{query}"))!;

    private async Task<ImportJobResponse> ImportAsync(string csv)
    {
        var response = await UploadAsync(csv, "sales.csv");
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return await api.WaitForJobAsync((await response.Content.ReadFromJsonAsync<ImportJobResponse>())!.Id);
    }

    private async Task<HttpResponseMessage> UploadAsync(string content, string fileName)
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes(content)), "file", fileName }
        };
        return await api.CreateClient().PostAsync("/api/imports", form);
    }
}
