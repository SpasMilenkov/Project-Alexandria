using Alexandria.Common.Policies;
using Alexandria.Dto.Directories;
using Alexandria.Dto.Trash;
using Alexandria.Repositories.Copying;
using Alexandria.Repositories.Projections;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Repositories;

public partial class DirectoryRepository
{
    /// <inheritdoc/>
    public Task LockTrashAsync(Guid userId, CancellationToken ct = default) => context.LockTrashAsync(userId, ct);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RestoredItemDto>> RestoreFromTrashAsync(TrashSelection selection, Guid userId,
        CancellationToken ct = default)
    {
        // Two restores can bring back the same parent folder, so the second one waits and then
        // finds it live.
        await context.LockTrashAsync(userId, ct);

        var restorableSince = TrashRetentionPolicy.RestorableSince(DateTime.UtcNow);
        var files = await GetFilesToRestoreAsync(selection.FileIds, userId, restorableSince, ct);
        var folders = await GetFoldersToRestoreAsync(selection.DirectoryIds, files, userId, restorableSince, ct);

        // Renamed while still in the trash, so a taken name never becomes live.
        await NumberTakenFolderNamesAsync(folders, userId, ct);
        await NumberTakenFileNamesAsync(files, folders, userId, ct);

        await BringBackFilesAsync(files, folders.Values, userId, ct);
        await BringBackFoldersAsync(folders.Keys, userId, ct);

        var chosenFolders = selection.DirectoryIds
            .Where(id => folders.TryGetValue(id, out var folder) && folder.WithContents)
            .ToList();

        return await DescribeRestoredAsync(chosenFolders, files.Select(f => f.Id).ToList(), userId, ct);
    }

    private async Task<List<RestoreFileRow>> GetFilesToRestoreAsync(Guid[] fileIds, Guid userId,
        DateTime restorableSince, CancellationToken ct)
    {
        if (fileIds.Length == 0) return [];

        // A file without a current version has no content left to bring back.
        return await context.Files
            .Where(f => fileIds.AsEnumerable().Contains(f.Id)
                        && f.OwnerId == userId
                        && f.DeletedAt > restorableSince
                        && f.CurrentVersionId != null)
            .Select(f => new RestoreFileRow
            {
                Id = f.Id,
                DirectoryId = f.DirectoryId,
                Name = f.Name,
                DeletedAt = f.DeletedAt!.Value
            })
            .ToListAsync(ct);
    }

    /// <summary>
    /// The chosen folders with the subfolders deleted together with them, and every deleted folder
    /// above a chosen item, which would hide it otherwise.
    /// </summary>
    private async Task<Dictionary<Guid, RestoreFolderRow>> GetFoldersToRestoreAsync(Guid[] directoryIds,
        List<RestoreFileRow> files, Guid userId, DateTime restorableSince, CancellationToken ct)
    {
        var fileFolderIds = files.Select(f => f.DirectoryId).OfType<Guid>().Distinct().ToArray();

        // UNION rather than UNION ALL drops repeated rows, so a broken parent cycle ends the walk
        var folders = await context.Database.SqlQuery<RestoreFolderRow>($"""
                                                                         WITH RECURSIVE contents AS (
                                                                             SELECT "Id", "ParentId", "DeletedAt"
                                                                             FROM "Directories"
                                                                             WHERE "Id" = ANY({directoryIds})
                                                                               AND "OwnerId" = {userId}
                                                                               AND "DeletedAt" > {restorableSince}

                                                                             UNION

                                                                             SELECT d."Id", d."ParentId", d."DeletedAt"
                                                                             FROM "Directories" d
                                                                             JOIN contents c ON d."ParentId" = c."Id"
                                                                                            AND d."DeletedAt" = c."DeletedAt"
                                                                         ),
                                                                         above AS (
                                                                             SELECT "Id", "ParentId"
                                                                             FROM "Directories"
                                                                             WHERE "OwnerId" = {userId}
                                                                               AND ("Id" IN (SELECT "ParentId" FROM contents)
                                                                                    OR "Id" = ANY({fileFolderIds}))

                                                                             UNION

                                                                             SELECT d."Id", d."ParentId"
                                                                             FROM "Directories" d
                                                                             JOIN above a ON d."Id" = a."ParentId"
                                                                         )
                                                                         SELECT d."Id", d."ParentId", d."Name", d."DeletedAt",
                                                                                d."Id" IN (SELECT "Id" FROM contents) AS "WithContents"
                                                                         FROM "Directories" d
                                                                         WHERE d."DeletedAt" IS NOT NULL
                                                                           AND (d."Id" IN (SELECT "Id" FROM contents)
                                                                                OR d."Id" IN (SELECT "Id" FROM above))
                                                                         """)
            .ToListAsync(ct);

        return folders.ToDictionary(f => f.Id);
    }

    // What was deleted together with its folder shared it peacefully before, so it keeps its name.
    // That includes two files with the same name, which come back as they were.
    private static bool ComesWithFolder(Guid? folderId, DateTime deletedAt,
        Dictionary<Guid, RestoreFolderRow> folders) =>
        folderId is { } id
        && folders.TryGetValue(id, out var folder)
        && folder.WithContents
        && folder.DeletedAt == deletedAt;

    private async Task NumberTakenFolderNamesAsync(Dictionary<Guid, RestoreFolderRow> folders, Guid userId,
        CancellationToken ct)
    {
        var comingAlong = folders.Values.ToLookup(f => ComesWithFolder(f.ParentId, f.DeletedAt, folders));
        var placed = comingAlong[false].ToList();
        if (placed.Count == 0) return;

        var parentIds = placed.Select(f => f.ParentId).Distinct().Order().ToList();

        // Always in the same order, so two requests never wait for each other.
        foreach (var parentId in parentIds)
            await context.LockDirectoryNamesAsync(parentId, userId, ct);

        var live = await context.Directories
            .Where(d => d.OwnerId == userId && d.DeletedAt == null && parentIds.Contains(d.ParentId))
            .Select(d => new { d.ParentId, d.Name })
            .ToListAsync(ct);

        var taken = new TakenNames(StringComparer.Ordinal);

        foreach (var folder in live)
            taken.Add(folder.ParentId, folder.Name);

        foreach (var folder in comingAlong[true])
            taken.Add(folder.ParentId, folder.Name);

        foreach (var folder in placed.OrderByDescending(f => f.DeletedAt).ThenBy(f => f.Id))
        {
            var name = taken.Claim(folder.ParentId, folder.Name, keepExtension: false);
            if (name == folder.Name) continue;

            await context.Directories
                .Where(d => d.Id == folder.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Name, name), ct);
        }
    }

    private async Task NumberTakenFileNamesAsync(List<RestoreFileRow> restoring,
        Dictionary<Guid, RestoreFolderRow> folders, Guid userId, CancellationToken ct)
    {
        var placed = restoring.Where(f => !ComesWithFolder(f.DirectoryId, f.DeletedAt, folders)).ToList();
        if (placed.Count == 0) return;

        var folderIds = placed.Select(f => f.DirectoryId).Distinct().Order().ToList();

        foreach (var folderId in folderIds)
            await context.LockFileNamesAsync(folderId, userId, ct);

        var restoredWithContents = folderIds
            .OfType<Guid>()
            .Where(id => folders.TryGetValue(id, out var folder) && folder.WithContents)
            .ToList();

        // The other files coming back with a folder are as good as live.
        var live = await context.Files
            .Where(f => f.OwnerId == userId
                        && folderIds.Contains(f.DirectoryId)
                        && (f.DeletedAt == null
                            || context.Directories.Any(d => d.Id == f.DirectoryId
                                                            && restoredWithContents.Contains(d.Id)
                                                            && d.DeletedAt == f.DeletedAt)))
            .Select(f => new { f.DirectoryId, f.Name })
            .ToListAsync(ct);

        var taken = new TakenNames(StringComparer.OrdinalIgnoreCase);

        foreach (var file in live)
            taken.Add(file.DirectoryId, file.Name);

        foreach (var file in placed.OrderByDescending(f => f.DeletedAt).ThenBy(f => f.Id))
        {
            var name = taken.Claim(file.DirectoryId, file.Name, keepExtension: true);
            if (name == file.Name) continue;

            await context.Files
                .Where(f => f.Id == file.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.Name, name), ct);
        }
    }

    // Has to run while the folders are still in the trash, because their deletion time is what
    // picks the files that belong to them.
    private async Task BringBackFilesAsync(List<RestoreFileRow> files, IReadOnlyCollection<RestoreFolderRow> folders,
        Guid userId, CancellationToken ct)
    {
        var fileIds = files.Select(f => f.Id).ToArray();
        var folderIds = folders.Where(f => f.WithContents).Select(f => f.Id).ToArray();

        if (fileIds.Length == 0 && folderIds.Length == 0) return;

        await context.Database.ExecuteSqlInterpolatedAsync($"""
                                                            WITH restoring AS (
                                                                SELECT "Id", "DeletedAt", "CurrentVersionId"
                                                                FROM "Files"
                                                                WHERE "Id" = ANY({fileIds})

                                                                UNION

                                                                SELECT f."Id", f."DeletedAt", f."CurrentVersionId"
                                                                FROM "Files" f
                                                                JOIN "Directories" d ON d."Id" = f."DirectoryId"
                                                                                    AND d."DeletedAt" = f."DeletedAt"
                                                                WHERE d."Id" = ANY({folderIds})
                                                                  AND f."OwnerId" = {userId}
                                                            ),
                                                            restored_versions AS (
                                                                UPDATE "FileVersions" v
                                                                SET
                                                                    "DeletedAt" = NULL,
                                                                    "UpdatedAt" = NOW(),
                                                                    "UpdatedBy" = {userId}
                                                                FROM restoring r
                                                                WHERE v."FileId" = r."Id"
                                                                  AND v."DeletedAt" IS NOT NULL
                                                                  -- Deleting the last version trashes the file a moment later, so
                                                                  -- those two times differ
                                                                  AND (v."DeletedAt" = r."DeletedAt" OR v."Id" = r."CurrentVersionId")
                                                            )
                                                            UPDATE "Files" f
                                                            SET
                                                                "DeletedAt" = NULL,
                                                                "UpdatedAt" = NOW(),
                                                                "UpdatedBy" = {userId}
                                                            FROM restoring r
                                                            WHERE f."Id" = r."Id"
                                                            """, ct);
    }

    private async Task BringBackFoldersAsync(IReadOnlyCollection<Guid> folderIds, Guid userId, CancellationToken ct)
    {
        if (folderIds.Count == 0) return;

        await context.Directories
            .Where(d => folderIds.Contains(d.Id))
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.DeletedAt, (DateTime?)null)
                .SetProperty(d => d.UpdatedAt, DateTime.UtcNow)
                .SetProperty(d => d.UpdatedBy, userId), ct);
    }

    private async Task<IReadOnlyList<RestoredItemDto>> DescribeRestoredAsync(List<Guid> folderIds, List<Guid> fileIds,
        Guid userId, CancellationToken ct)
    {
        var folders = await context.Directories
            .Where(d => folderIds.Contains(d.Id))
            .Select(d => new RestoredRow { Id = d.Id, IsDirectory = true, Name = d.Name, ParentId = d.ParentId })
            .ToListAsync(ct);

        var files = await context.Files
            .Where(f => fileIds.Contains(f.Id))
            .Select(f => new RestoredRow { Id = f.Id, IsDirectory = false, Name = f.Name, ParentId = f.DirectoryId })
            .ToListAsync(ct);

        List<RestoredRow> restored = [.. folders, .. files];

        var paths = await GetPathsWithTrashAsync(
            restored.Select(r => r.ParentId).OfType<Guid>().Distinct().ToArray(), userId, ct);

        return restored
            .Select(r => new RestoredItemDto
            {
                Id = r.Id,
                IsDirectory = r.IsDirectory,
                Name = r.Name,
                Location = r.ParentId is { } parentId
                    ? paths.GetValueOrDefault(parentId, []).Select(p => new PathPartDto(p.Id, p.Name)).ToList()
                    : []
            })
            .ToList();
    }
}
