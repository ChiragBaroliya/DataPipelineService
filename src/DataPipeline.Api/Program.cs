using DataPipeline.Api.Imports;
using DataPipeline.Infrastructure;
using DataPipeline.Infrastructure.Importing;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var importOptions = builder.Configuration.GetSection(ImportOptions.Section).Get<ImportOptions>() ?? new ImportOptions();
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = importOptions.MaxUploadBytes);

builder.Services.AddOpenApi();
builder.Services.AddInfrastructure();
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.UseHttpsRedirection();
app.MapImportEndpoints();
app.MapHealthChecks("/health");

app.Run();

public partial class Program;
