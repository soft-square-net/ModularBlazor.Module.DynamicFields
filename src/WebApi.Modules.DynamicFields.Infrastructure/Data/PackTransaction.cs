using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.DynamicFields.Core;

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;

/// <summary><see cref="IPackTransaction"/> over the module's context (the one its repositories save through).</summary>
public sealed class PackTransaction(DynamicFieldsDbContext db) : IPackTransaction
{
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) =>
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var result = await work(ct);
            await transaction.CommitAsync(ct);
            return result;
        });
}
