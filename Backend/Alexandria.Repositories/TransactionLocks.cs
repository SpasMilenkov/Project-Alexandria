using Alexandria.Data.Context;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Repositories;

/// <summary>
/// Locks that last until the caller's transaction ends, so two requests can't pick the same free
/// name, or restore into a folder while it is being deleted. Advisory locks rather than row locks,
/// because Home has no row to lock.
/// </summary>
internal static class TransactionLocks
{
    extension(AlexandriaDbContext context)
    {
        public Task LockFileNamesAsync(Guid? directoryId, Guid ownerId, CancellationToken ct) =>
            context.LockAsync($"file-names:{ownerId}:{directoryId}", ct);

        public Task LockDirectoryNamesAsync(Guid? parentId, Guid ownerId, CancellationToken ct) =>
            context.LockAsync($"directory-names:{ownerId}:{parentId}", ct);

        public Task LockTrashAsync(Guid ownerId, CancellationToken ct) =>
            context.LockAsync($"trash:{ownerId}", ct);

        private Task LockAsync(string key, CancellationToken ct) =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}
