using Npgsql;

namespace DataPipeline.Infrastructure.Persistence;

public static class TransientErrors
{
    /// <summary>True for database problems that usually go away, such as a lost connection or a deadlock.</summary>
    public static bool IsTransient(Exception? exception)
    {
        // EF Core wraps database errors, so look inside.
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is NpgsqlException { IsTransient: true })
                return true;

            // The server is shutting down or restarting.
            if (exception is PostgresException { SqlState: PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CrashShutdown })
                return true;
        }

        return false;
    }
}
