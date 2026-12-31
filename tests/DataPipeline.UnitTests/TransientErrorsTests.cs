using DataPipeline.Infrastructure.Persistence;
using Npgsql;

namespace DataPipeline.UnitTests;

public class TransientErrorsTests
{
    [Theory]
    [InlineData(PostgresErrorCodes.DeadlockDetected, true)]
    [InlineData(PostgresErrorCodes.AdminShutdown, true)]
    [InlineData(PostgresErrorCodes.CannotConnectNow, true)]
    [InlineData(PostgresErrorCodes.UniqueViolation, false)]
    [InlineData(PostgresErrorCodes.InvalidPassword, false)]
    public void Recognises_database_errors_that_go_away(string sqlState, bool expected)
    {
        var wrapped = new InvalidOperationException("EF Core", new PostgresException("message", "ERROR", "ERROR", sqlState));

        Assert.Equal(expected, TransientErrors.IsTransient(wrapped));
    }

    [Fact]
    public void Lost_connection_is_transient() =>
        Assert.True(TransientErrors.IsTransient(new NpgsqlException("Connection lost", new IOException())));

    [Fact]
    public void Other_errors_are_not_transient() =>
        Assert.False(TransientErrors.IsTransient(new IOException("Disk error")));
}
