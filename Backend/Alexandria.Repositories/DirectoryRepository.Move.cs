using Alexandria.Common.Exceptions.Directories;
using Alexandria.Dto.Moves;
using Alexandria.Repositories.Copying;
using Alexandria.Repositories.Projections;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Repositories;

public partial class DirectoryRepository
{
    /// <inheritdoc/>
    public async Task<MovedDirectories> MoveDirectoriesAsync(Guid[] ids, Guid? destinationId, Guid userId,
        IReadOnlyDictionary<Guid, string>? names = null, CancellationToken ct = default)
    {
        var folders = await GetWithFoldersAboveAsync(ids, destinationId, userId, ct);

        if (destinationId is { } destination && !folders.ContainsKey(destination))
            throw new InvalidDirectoryDestinationException(destination);

        if (ids.Any(id => !folders.ContainsKey(id)))
            throw new DirectoriesNotFoundException(ids);

        var chosen = ids.ToHashSet();

        if (destinationId is { } target && (chosen.Contains(target) || IsInsideAny(target, chosen, folders)))
            throw new DirectoryMoveException(ids, destinationId, "a folder can't be moved into itself or its subfolders.");

        // A chosen folder inside another chosen one travels with it, so it keeps its place there.
        var moving = ids
            .Select(id => folders[id])
            .Where(f => f.ParentId != destinationId && !IsInsideAny(f.Id, chosen, folders))
            .ToList();

        if (moving.Count == 0) return new MovedDirectories { Ids = [], Renamed = [] };

        await locks.LockDirectoryNamesAsync(destinationId, userId, ct);

        var taken = await context.Directories
            .Where(d => d.OwnerId == userId && d.ParentId == destinationId && d.DeletedAt == null)
            .Select(d => d.Name)
            .ToHashSetAsync(ct);

        var placed = MovedNames.Claim(moving.Select(f => (f.Id, f.Name)), names, taken, keepExtension: false);
        var placedIds = placed.Select(p => p.Id).ToArray();
        var placedNames = placed.Select(p => p.Name).ToArray();

        // The name changes together with the parent, because the old name may be taken in the new one.
        await context.Database.ExecuteSqlInterpolatedAsync($"""
                                                            UPDATE "Directories" d
                                                            SET
                                                                "ParentId" = {destinationId}::uuid,
                                                                "Name" = placed."Name",
                                                                "UpdatedAt" = NOW(),
                                                                "UpdatedBy" = {userId}
                                                            FROM unnest({placedIds}, {placedNames}) AS placed("Id", "Name")
                                                            WHERE d."Id" = placed."Id"
                                                            """, ct);

        return new MovedDirectories { Ids = placedIds, Renamed = MovedNames.OnlyRenamed(placed) };
    }

    private async Task<Dictionary<Guid, MoveFolderRow>> GetWithFoldersAboveAsync(Guid[] ids, Guid? destinationId,
        Guid userId, CancellationToken ct)
    {
        Guid[] startIds = destinationId is { } destination ? [.. ids, destination] : ids;

        var folders = await context.Database.SqlQuery<MoveFolderRow>($"""
                                                                      WITH RECURSIVE above AS (
                                                                          SELECT "Id", "ParentId", "Name"
                                                                          FROM "Directories"
                                                                          WHERE "Id" = ANY({startIds})
                                                                            AND "OwnerId" = {userId}
                                                                            AND "DeletedAt" IS NULL

                                                                          UNION

                                                                          SELECT d."Id", d."ParentId", d."Name"
                                                                          FROM "Directories" d
                                                                          JOIN above a ON d."Id" = a."ParentId"
                                                                          WHERE d."DeletedAt" IS NULL
                                                                      )
                                                                      SELECT "Id", "ParentId", "Name"
                                                                      FROM above
                                                                      """)
            .ToListAsync(ct);

        return folders.ToDictionary(f => f.Id);
    }

    private static bool IsInsideAny(Guid folderId, HashSet<Guid> chosen, Dictionary<Guid, MoveFolderRow> folders)
    {
        var parentId = folders[folderId].ParentId;

        while (parentId is { } id && folders.TryGetValue(id, out var parent))
        {
            if (chosen.Contains(id)) return true;

            parentId = parent.ParentId;
        }

        return false;
    }
}
