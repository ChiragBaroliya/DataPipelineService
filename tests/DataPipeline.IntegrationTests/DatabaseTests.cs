using System.Net;
using DataPipeline.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DataPipeline.IntegrationTests;

[Collection(ApiCollection.Name)]
public class DatabaseTests(ApiFixture api) : IAsyncLifetime
{
    public Task InitializeAsync() => api.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Health_endpoint_reports_the_database_is_reachable()
    {
        var response = await api.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public Task Migrations_create_all_tables_and_match_the_model() => api.WithDbAsync(async db =>
    {
        var tables = await db.Database
            .SqlQuery<string>($"SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public'")
            .ToListAsync();

        Assert.Contains("ImportJobs", tables);
        Assert.Contains("Records", tables);
        Assert.Contains("ImportErrors", tables);
        Assert.False(db.Database.HasPendingModelChanges());
    });

    [Fact]
    public async Task Job_and_error_survive_a_round_trip()
    {
        var job = new ImportJob { FileName = "sales.csv" };
        job.Start();
        job.Complete(); // the worker leaves finished jobs alone

        await api.WithDbAsync(async db =>
        {
            db.Add(job);
            db.Add(new ImportError { ImportJobId = job.Id, RowNumber = 7, Reason = "Quantity is required" });
            await db.SaveChangesAsync();
        });

        await api.WithDbAsync(async db =>
        {
            var savedJob = await db.ImportJobs.SingleAsync(j => j.Id == job.Id);
            var savedError = await db.ImportErrors.SingleAsync(e => e.ImportJobId == job.Id);

            Assert.Equal(ImportStatus.Completed, savedJob.Status);
            Assert.Equal(7, savedError.RowNumber);
        });
    }

    [Fact]
    public Task Same_order_and_sku_cannot_be_stored_twice() => api.WithDbAsync(async db =>
    {
        var job = new ImportJob { FileName = "sales.csv" };
        db.Add(job);
        db.AddRange(NewRecord(job.Id), NewRecord(job.Id));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    });

    private static SalesRecord NewRecord(Guid jobId) => new()
    {
        ImportJobId = jobId,
        OrderNumber = "ORD-1",
        ProductSku = "SKU-1",
        ProductName = "Keyboard",
        Quantity = 2,
        UnitPrice = 49.99m,
        SaleDate = new DateOnly(2026, 1, 15)
    };
}
