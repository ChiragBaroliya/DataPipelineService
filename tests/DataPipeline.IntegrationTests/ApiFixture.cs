using System.Net.Http.Json;
using DataPipeline.Api.Imports;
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
    public string StoragePath { get; } = Path.Combine(Path.GetTempPath(), $"datapipeline-tests-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development"); // applies migrations on startup
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = GetTestConnectionString(),
                ["Imports:StoragePath"] = StoragePath
            }));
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
