using Alexandria.Common;
using Alexandria.Data.Context;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Data;

/// <summary>
/// Postgres advisory locks rather than row locks, because Home has no row to lock.
/// </summary>
public sealed class TransactionLocks(AlexandriaDbContext context) : ITransactionLocks
{
    /// <inheritdoc/>
    public Task LockTreeAsync(Guid ownerId, CancellationToken ct = default) =>
        LockAsync($"tree:{ownerId}", ct);

    /// <inheritdoc/>
    public Task LockDirectoryNamesAsync(Guid? parentId, Guid ownerId, CancellationToken ct = default) =>
        LockAsync($"directory-names:{ownerId}:{parentId}", ct);

    /// <inheritdoc/>
    public Task LockFileNamesAsync(Guid? directoryId, Guid ownerId, CancellationToken ct = default) =>
        LockAsync($"file-names:{ownerId}:{directoryId}", ct);

    private Task LockAsync(string key, CancellationToken ct) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
}
