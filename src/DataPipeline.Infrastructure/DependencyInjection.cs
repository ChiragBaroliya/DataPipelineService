using DataPipeline.Infrastructure.Importing;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DataPipeline.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("Database")
                ?? throw new InvalidOperationException(
                    "Connection string 'Database' is missing. Set it with user-secrets or ConnectionStrings__Database.");
            options.UseNpgsql(connectionString);
        });

        services.AddOptions<ImportOptions>().BindConfiguration(ImportOptions.Section);
        services.AddSingleton<ImportFileStore>();
        services.AddScoped<SalesRecordWriter>();
        services.AddScoped<ImportProcessor>();
        services.AddSingleton<DatabaseRetry>();
        services.AddSingleton<ImportSignal>();
        services.AddHostedService<ImportWorker>();

        return services;
    }
}
