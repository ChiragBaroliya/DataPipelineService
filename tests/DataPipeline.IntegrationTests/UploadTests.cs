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

    public Task DisposeAsync()
    {
        // No test may leave an uploaded file behind.
        if (Directory.Exists(api.StoragePath))
            Assert.Empty(Directory.GetFiles(api.StoragePath));
        return Task.CompletedTask;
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
    public async Task Bad_row_fails_the_job_and_counts_only_saved_rows()
    {
        var job = await ImportAsync(await SampleAsync(1_500) + "O1,S1,Mouse,many,5,2026-01-01,\n");

        Assert.Equal("Failed", job.Status);
        Assert.Equal("Row 1502: Quantity must be a whole number.", job.FailureReason);
        Assert.Equal(1_000, job.SavedRows);
        await api.WithDbAsync(async db => Assert.Equal(1_000, await db.Records.CountAsync()));
    }

    [Fact]
    public async Task Importing_the_same_file_twice_adds_nothing()
    {
        var csv = await SampleAsync(100);
        await ImportAsync(csv);

        var second = await ImportAsync(csv);

        Assert.Equal("Failed", second.Status);
        Assert.Contains("already imported", second.FailureReason);
        await api.WithDbAsync(async db => Assert.Equal(100, await db.Records.CountAsync()));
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

    private static async Task<string> SampleAsync(int rows)
    {
        var writer = new StringWriter { NewLine = "\n" };
        await SampleCsv.WriteAsync(writer, rows);
        return writer.ToString();
    }

    private async Task<ImportJobResponse> ImportAsync(string csv)
    {
        var response = await UploadAsync(csv, "sales.csv");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ImportJobResponse>())!;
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
