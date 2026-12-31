using System.Net;
using System.Net.Http.Json;
using DataPipeline.Api.Imports;
using DataPipeline.SampleData;
using Microsoft.EntityFrameworkCore;

namespace DataPipeline.IntegrationTests;

[Collection(ApiCollection.Name)]
public class CancelTests(ApiFixture api) : IAsyncLifetime
{
    public Task InitializeAsync() => api.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Running_and_waiting_jobs_can_be_cancelled()
    {
        const int rows = 100_000;
        var writer = new StringWriter { NewLine = "\n" };
        await SampleCsv.WriteAsync(writer, rows);
        var client = api.CreateClient();
        var runningId = await api.AddJobAsync(writer.ToString());
        while ((await client.GetFromJsonAsync<ImportJobResponse>($"/api/imports/{runningId}"))!.TotalRows == 0)
            await Task.Delay(20);
        var waitingId = await api.AddJobAsync(SampleCsv.Header + "\nWAITING,S1,Mouse,1,5,2026-01-01,\n");

        var waiting = await CancelAsync(waitingId);
        var running = await CancelAsync(runningId);
        // A later job finishing proves that the worker has moved on.
        var next = await api.WaitForJobAsync(await api.AddJobAsync(SampleCsv.Header + "\nNEXT,S1,Mouse,1,5,2026-01-01,\n"));

        Assert.Equal(("Cancelled", 0), (waiting.Status, waiting.TotalRows));
        Assert.Equal("Cancelled", running.Status);
        Assert.InRange(running.SavedRows, 1, rows - 1);
        Assert.Equal("Completed", next.Status);

        var after = await client.GetFromJsonAsync<ImportJobResponse>($"/api/imports/{runningId}");
        Assert.Equal(("Cancelled", running.SavedRows), (after!.Status, after.SavedRows));
        await api.WithDbAsync(async db =>
        {
            Assert.Equal(running.SavedRows, await db.Records.CountAsync(r => r.ImportJobId == runningId));
            Assert.Equal(0, await db.Records.CountAsync(r => r.ImportJobId == waitingId));
        });
        Assert.False(File.Exists(Path.Combine(api.StoragePath, $"{waitingId}.csv")));
        Assert.False(File.Exists(Path.Combine(api.StoragePath, $"{runningId}.csv")));
    }

    [Fact]
    public async Task Finished_job_cannot_be_cancelled()
    {
        var id = await api.AddJobAsync(SampleCsv.Header + "\nO1,S1,Mouse,1,5,2026-01-01,\n");
        await api.WaitForJobAsync(id);

        var response = await api.CreateClient().PostAsync($"/api/imports/{id}/cancel", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Completed", (await api.WaitForJobAsync(id)).Status);
    }

    [Fact]
    public async Task Unknown_job_cannot_be_cancelled()
    {
        var response = await api.CreateClient().PostAsync($"/api/imports/{Guid.NewGuid()}/cancel", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<ImportJobResponse> CancelAsync(Guid id)
    {
        var response = await api.CreateClient().PostAsync($"/api/imports/{id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportJobResponse>())!;
    }
}
