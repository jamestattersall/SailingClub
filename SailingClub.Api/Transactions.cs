using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace SailingClub.Api;

/// <summary>
/// Explicit transactions under the connection's retry strategy (EnableRetryOnFailure in Program.cs refuses a transaction
/// begun outside one). If a brief Azure SQL fault makes the work run again, everything the failed try left tracked is
/// discarded first, so the work passed to <see cref="RunAsync{T}"/> must create the entities it adds itself, each time.
/// The work commits the transaction itself; returning without committing rolls back.
/// </summary>
public static class Transactions
{
    public static Task<T> RunAsync<T>(DbContext db, Func<IDbContextTransaction, Task<T>> work)
    {
        var tries = 0;
        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            if (tries++ > 0) db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            return await work(tx);
        });
    }
}
