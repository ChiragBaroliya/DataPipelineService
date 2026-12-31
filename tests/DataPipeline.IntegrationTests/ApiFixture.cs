using System.Net.Http.Json;
using System.Text;
using DataPipeline.Api.Imports;
using DataPipeline.Core.Entities;
using DataPipeline.Infrastructure.Importing;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DataPipeline.IntegrationTests;

/// <summary>Runs the real API against the PostgreSQL database in ConnectionStrings:TestDatabase.</summary>
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "API";
}

public class ApiFixture : WebApplicationFactory<Program>
{
    public CommitFaults CommitFaults { get; } = new();

    public string StoragePath { get; } = Path.Combine(Path.GetTempPath(), $"datapipeline-tests-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development"); // applies migrations on startup
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = GetTestConnectionString(),
                ["Imports:StoragePath"] = StoragePath,
                ["Imports:RetryDelay"] = "00:00:00.200"
            }));
        builder.ConfigureServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(CommitFaults)));
    }

    /// <summary>Starts waiting jobs now instead of at the worker's next check.</summary>
    public void NotifyWorker() => Services.GetRequiredService<ImportSignal>().Notify();

    /// <summary>Queues a job without going through the upload endpoint.</summary>
    public async Task<Guid> AddJobAsync(string csv)
    {
        var job = new ImportJob { FileName = "sales.csv" };
        await Services.GetRequiredService<ImportFileStore>()
            .SaveAsync(job.Id, new MemoryStream(Encoding.UTF8.GetBytes(csv)), default);
        await WithDbAsync(async db =>
        {
            db.Add(job);
            await db.SaveChangesAsync();
        });
        NotifyWorker();
        return job.Id;
    }

    /// <summary>Empties the test database.</summary>
    public Task ResetAsync() => WithDbAsync(db =>
        db.Database.ExecuteSqlRawAsync("""TRUNCATE "ImportJobs", "Records", "ImportErrors" """));

    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>Asks the API about a job until it has finished.</summary>
    public async Task<ImportJobResponse> WaitForJobAsync(Guid id)
    {
        var client = CreateClient();
        for (var i = 0; i < 300; i++)
        {
            var job = await client.GetFromJsonAsync<ImportJobResponse>($"/api/imports/{id}");
            if (job!.FinishedAt is not null)
                return job;
            await Task.Delay(100);
        }

        throw new TimeoutException($"Import {id} did not finish in 30 seconds.");
    }

    private static string GetTestConnectionString()
    {
        var connectionString = new ConfigurationBuilder()
            .AddUserSecrets<Program>()
            .AddEnvironmentVariables()
            .Build()
            .GetConnectionString("TestDatabase")
            ?? throw new InvalidOperationException(
                "Set ConnectionStrings:TestDatabase with user-secrets or ConnectionStrings__TestDatabase.");

        // Guards against running the tests on real data by mistake.
        var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
        if (database?.EndsWith("_test", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("The test database name must end with '_test'.");

        return connectionString;
    }
}
