using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace DataPipeline.IntegrationTests;

/// <summary>Makes chosen commits fail as if the connection dropped.</summary>
public class CommitFaults : DbTransactionInterceptor
{
    private int _commits;
    private int[] _failBefore = [];
    private int[] _failAfter = [];

    /// <param name="failBefore">Commit numbers (from 1) that fail without saving.</param>
    /// <param name="failAfter">Commit numbers that are saved, but reported as failed.</param>
    public void Arm(int[] failBefore, int[] failAfter)
    {
        (_failBefore, _failAfter) = (failBefore, failAfter);
        _commits = 0;
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (_failBefore.Contains(++_commits))
            throw LostConnection();
        return ValueTask.FromResult(result);
    }

    public override Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (_failAfter.Contains(_commits))
            throw LostConnection();
        return Task.CompletedTask;
    }

    private static NpgsqlException LostConnection() => new("Connection lost (test)", new IOException());
}
