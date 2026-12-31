using System.Net;
using System.Net.Http.Json;
using System.Text;
using DataPipeline.Api.Imports;
using DataPipeline.Core.Entities;
using DataPipeline.Infrastructure.Importing;
using DataPipeline.SampleData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DataPipeline.IntegrationTests;

[Collection(ApiCollection.Name)]
public class BackgroundJobTests(ApiFixture api) : IAsyncLifetime
{
    public Task InitializeAsync() => api.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Upload_returns_a_pending_job_and_where_to_follow_it()
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(SampleCsv.Header + "\nO1,S1,Mouse,1,5,2026-01-01,\n"), "file", "sales.csv" }
        };

        var response = await api.CreateClient().PostAsync("/api/imports", form);
        var job = (await response.Content.ReadFromJsonAsync<ImportJobResponse>())!;

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("Pending", job.Status);
        Assert.Equal($"/api/imports/{job.Id}", response.Headers.Location?.ToString());
        Assert.Equal("Completed", (await api.WaitForJobAsync(job.Id)).Status);
    }

    [Fact]
    public async Task Interrupted_job_continues_without_repeating_rows()
    {
        // Recreate what a crash leaves behind: a Running job with its first 1,000 of 2,500 rows saved.
        var writer = new StringWriter { NewLine = "\n" };
        await SampleCsv.WriteAsync(writer, 2_500);
        var csv = Encoding.UTF8.GetBytes(writer.ToString());
        var job = new ImportJob { FileName = "sales.csv", TotalRows = 1_000, SavedRows = 1_000 };
        job.Start();
        var savedRows = await SalesCsvReader.ReadAsync(new MemoryStream(csv)).Take(1_000)
            .Select(row => SalesRowValidator.Validate(row, job.Id).Record!)
            .ToListAsync();
        await api.Services.GetRequiredService<ImportFileStore>().SaveAsync(job.Id, new MemoryStream(csv), default);
        await api.WithDbAsync(async db =>
        {
            db.Add(job);
            db.AddRange(savedRows);
            await db.SaveChangesAsync();
        });

        api.NotifyWorker();
        var finished = await api.WaitForJobAsync(job.Id);

        Assert.Equal("Completed", finished.Status);
        Assert.Equal((2_500, 2_500, 0, 0), (finished.TotalRows, finished.SavedRows, finished.FailedRows, finished.SkippedRows));
        await api.WithDbAsync(async db => Assert.Equal(2_500, await db.Records.CountAsync()));
    }

    [Fact]
    public async Task Job_whose_file_is_gone_fails_with_a_reason()
    {
        var job = new ImportJob { FileName = "sales.csv" };
        await api.WithDbAsync(async db =>
        {
            db.Add(job);
            await db.SaveChangesAsync();
        });

        api.NotifyWorker();
        var finished = await api.WaitForJobAsync(job.Id);

        Assert.Equal("Failed", finished.Status);
        Assert.Equal("The uploaded file is no longer available.", finished.FailureReason);
    }

    [Fact]
    public async Task Jobs_are_listed_newest_first_in_pages()
    {
        await api.WithDbAsync(async db =>
        {
            for (var i = 1; i <= 3; i++)
            {
                var job = new ImportJob { FileName = $"{i}.csv", CreatedAt = DateTimeOffset.UtcNow.AddMinutes(i) };
                job.Cancel(); // the worker leaves finished jobs alone
                db.Add(job);
            }
            await db.SaveChangesAsync();
        });

        var client = api.CreateClient();
        var first = (await client.GetFromJsonAsync<PagedResponse<ImportJobResponse>>("/api/imports?pageSize=2"))!;
        var second = (await client.GetFromJsonAsync<PagedResponse<ImportJobResponse>>("/api/imports?pageSize=2&page=2"))!;

        Assert.Equal(3, first.TotalCount);
        Assert.Equal(["3.csv", "2.csv"], first.Items.Select(j => j.FileName));
        Assert.Equal(["1.csv"], second.Items.Select(j => j.FileName));
    }

    [Fact]
    public async Task Unknown_job_is_not_found()
    {
        var response = await api.CreateClient().GetAsync($"/api/imports/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
