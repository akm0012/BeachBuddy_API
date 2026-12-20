using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BeachBuddy.IntegrationTests.V2;

// Start both SQL Server transactions before either acquires the store's revision lock.
// Count actual commit attempts after sign-in and creation, including a simulated failure after SaveChanges.
internal sealed class BeachListTransactions : DbTransactionInterceptor
{
    private readonly TaskCompletionSource both = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int started;
    private int attempts;
    internal int Attempts => attempts;
    internal bool Race { get; set; }
    internal bool AbortNext { get; set; }

    public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
        TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        if (Race)
        {
            if (Interlocked.Increment(ref started) == 2) both.SetResult();
            await both.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
        return result;
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref attempts);
        if (AbortNext)
        {
            AbortNext = false;
            throw new InvalidOperationException("Simulated Beach List commit failure");
        }
        return ValueTask.FromResult(result);
    }
}
