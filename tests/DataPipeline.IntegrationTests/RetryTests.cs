using DataPipeline.SampleData;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DataPipeline.IntegrationTests;

[Collection(ApiCollection.Name)]
public class RetryTests(ApiFixture api) : IAsyncLifetime
{
    public Task InitializeAsync() => api.ResetAsync();

    public Task DisposeAsync()
    {
        api.CommitFaults.Arm([], []);
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData(new[] { 1, 3, 6 }, new int[0])] // start, a batch and completion are not saved
    [InlineData(new int[0], new[] { 1, 3, 6 })] // they are saved, but the confirmation is lost
    public async Task Lost_connections_do_not_lose_or_double_count_rows(int[] failBefore, int[] failAfter)
    {
        var writer = new StringWriter { NewLine = "\n" };
        var badRows = await SampleCsv.WriteAsync(writer, 2_500, badPercent: 10);
        api.CommitFaults.Arm(failBefore, failAfter);

        var job = await api.WaitForJobAsync(await api.AddJobAsync(writer.ToString()));

        Assert.Equal("Completed", job.Status);
        Assert.Equal((2_500, 2_500 - badRows, badRows, 0), (job.TotalRows, job.SavedRows, job.FailedRows, job.SkippedRows));
        await AssertStoredAsync(2_500 - badRows, badRows);
    }

    [Fact]
    public async Task Import_survives_the_server_closing_its_connections()
    {
        const int rows = 30_000;
        var writer = new StringWriter { NewLine = "\n" };
        await SampleCsv.WriteAsync(writer, rows);
        string connectionString = "";
        await api.WithDbAsync(db =>
        {
            connectionString = db.Database.GetConnectionString()!;
            return Task.CompletedTask;
        });
        await using var admin = new NpgsqlConnection(connectionString + ";Pooling=false");
        await admin.OpenAsync();

        var jobId = await api.AddJobAsync(writer.ToString());
        var closed = 0;
        for (var i = 0; i < 500 && closed < 3; i++)
        {
            await using var command = new NpgsqlCommand("""
                SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity
                WHERE datname = current_database() AND pid <> pg_backend_pid() AND query LIKE '%INSERT INTO "Records"%' AND state <> 'idle'
                """, admin);
            closed += (int)(long)(await command.ExecuteScalarAsync())!;
            await Task.Delay(10);
        }
        NpgsqlConnection.ClearAllPools();

        var job = await api.WaitForJobAsync(jobId);

        Assert.True(closed > 0, "The test never caught the import saving.");
        Assert.Equal("Completed", job.Status);
        Assert.Equal((rows, rows, 0, 0), (job.TotalRows, job.SavedRows, job.FailedRows, job.SkippedRows));
        await AssertStoredAsync(rows, 0);
    }

    private Task AssertStoredAsync(int records, int errors) => api.WithDbAsync(async db =>
    {
        Assert.Equal(records, await db.Records.CountAsync());
        Assert.Equal(errors, await db.ImportErrors.CountAsync());
    });
}
