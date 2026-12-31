using DataPipeline.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DataPipeline.IntegrationTests;

/// <summary>Runs the real API against the PostgreSQL database in ConnectionStrings:TestDatabase.</summary>
public class ApiFixture : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development"); // applies migrations on startup
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:Database"] = GetTestConnectionString() }));
    }

    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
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
