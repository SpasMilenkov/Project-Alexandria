using Alexandria.Common.Policies;
using Alexandria.Dto.Files;
using Alexandria.Dto.Trash;
using Alexandria.Repositories.Projections;
using Alexandria.Repositories.Search;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Repositories;

// Deleting a folder stamps everything in it with the same time, so an equal DeletedAt is what
// tells "deleted along with the folder" from "was already in the trash".
public partial class DirectoryRepository
{
    /// <inheritdoc/>
    public async Task<PaginatedResult<TrashItemDto>> GetTrashAsync(Guid userId, TrashQuery query,
        CancellationToken ct = default)
    {
        var terms = SearchTerms.ParseOptional(query.NameContains);

        // Text made only of separators has no words to match.
        if (terms is { IsEmpty: true })
            return new PaginatedResult<TrashItemDto> { CurrentPage = query.Page, PageSize = query.PageSize };

        var rows = TrashedRows(userId, terms, query.DeletedAfter);
        IOrderedQueryable<TrashRow> ordered;

        if (terms is null)
        {
            ordered = rows
                .Where(r => !context.Directories.Any(d => d.Id == r.ParentId && d.DeletedAt == r.DeletedAt))
                .OrderByDescending(r => r.DeletedAt);
        }
        else
        {
            ordered = rows
                .OrderByNameScore(terms)
                .ThenByDescending(r => r.DeletedAt);
        }

        ordered = ordered
            .ThenByDescending(r => r.IsDirectory)
            .ThenBy(r => r.Name)
            .ThenBy(r => r.Id);

        return await ToTrashPageAsync(ordered, userId, query.Page, query.PageSize, ct);
    }

    /// <inheritdoc/>
    public async Task<PaginatedResult<TrashItemDto>?> GetTrashContentsAsync(Guid directoryId, Guid userId, int page,
        int pageSize, CancellationToken ct = default)
    {
        var restorableSince = TrashRetentionPolicy.RestorableSince(DateTime.UtcNow);

        var deletedAt = await context.Directories
            .Where(d => d.Id == directoryId && d.OwnerId == userId && d.DeletedAt > restorableSince)
            .Select(d => d.DeletedAt)
            .FirstOrDefaultAsync(ct);

        if (deletedAt is null) return null;

        var ordered = TrashedRows(userId, terms: null, deletedAfter: null)
            .Where(r => r.ParentId == directoryId && r.DeletedAt == deletedAt)
            .OrderByDescending(r => r.IsDirectory)
            .ThenBy(r => r.Name)
            .ThenBy(r => r.Id);

        return await ToTrashPageAsync(ordered, userId, page, pageSize, ct);
    }

    private IQueryable<TrashRow> TrashedRows(Guid userId, SearchTerms? terms, DateOnly? deletedAfter)
    {
        var restorableSince = TrashRetentionPolicy.RestorableSince(DateTime.UtcNow);

        var directories = context.Directories
            .AsNoTracking()
            .Where(d => d.OwnerId == userId && d.DeletedAt > restorableSince)
            .WhereDeletedWithin(deletedAfter, before: null);

        // A file without a current version has no content left to bring back.
        var files = context.Files
            .AsNoTracking()
            .Where(f => f.OwnerId == userId && f.DeletedAt > restorableSince && f.CurrentVersionId != null)
            .WhereDeletedWithin(deletedAfter, before: null);

        if (terms is not null)
        {
            directories = directories.WhereNameMatches(terms);
            files = files.WhereNameMatches(terms);
        }

        return directories
            .Select(d => new TrashRow
            {
                Id = d.Id,
                IsDirectory = true,
                Name = d.Name,
                ParentId = d.ParentId,
                DeletedAt = d.DeletedAt,
                NormalizedName = d.NormalizedName,
                SearchVector = d.SearchVector
            })
            .Concat(files.Select(f => new TrashRow
            {
                Id = f.Id,
                IsDirectory = false,
                Name = f.Name,
                ParentId = f.DirectoryId,
                DeletedAt = f.DeletedAt,
                NormalizedName = f.NormalizedName,
                SearchVector = f.SearchVector
            }));
    }

    private async Task<PaginatedResult<TrashItemDto>> ToTrashPageAsync(IQueryable<TrashRow> ordered, Guid userId,
        int page, int pageSize, CancellationToken ct)
    {
        var totalCount = await ordered.CountAsync(ct);
        var rows = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new { r.Id, r.IsDirectory, r.Name, r.ParentId, r.DeletedAt })
            .ToListAsync(ct);

        var totals = await GetTrashFolderTotalsAsync(
            rows.Where(r => r.IsDirectory).Select(r => r.Id).ToArray(), ct);
        var fileSizes = await GetCurrentSizesAsync(
            rows.Where(r => !r.IsDirectory).Select(r => r.Id).ToArray(), ct);
        var paths = await GetPathsWithTrashAsync(
            rows.Select(r => r.ParentId).OfType<Guid>().Distinct().ToArray(), userId, ct);

        var items = rows
            .Select(r =>
            {
                var folder = totals.GetValueOrDefault(r.Id);
                var deletedAt = r.DeletedAt!.Value;

                return new TrashItemDto
                {
                    Id = r.Id,
                    IsDirectory = r.IsDirectory,
                    Name = r.Name,
                    DeletedAt = deletedAt,
                    RestorableUntil = deletedAt + TrashRetentionPolicy.RetentionPeriod,
                    Size = folder?.Size ?? fileSizes.GetValueOrDefault(r.Id),
                    FileCount = folder?.FileCount ?? 0,
                    DirectoryCount = folder?.DirectoryCount ?? 0,
                    Location = r.ParentId is { } parentId ? paths.GetValueOrDefault(parentId, []) : []
                };
            })
            .ToList();

        return new PaginatedResult<TrashItemDto>
        {
            Items = items,
            CurrentPage = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };
    }

    private async Task<Dictionary<Guid, long>> GetCurrentSizesAsync(Guid[] fileIds, CancellationToken ct)
    {
        if (fileIds.Length == 0) return [];

        return await context.Files
            .Where(f => fileIds.Contains(f.Id))
            .Select(f => new { f.Id, f.CurrentVersion.Size })
            .ToDictionaryAsync(f => f.Id, f => f.Size, ct);
    }

    private async Task<Dictionary<Guid, TrashFolderTotals>> GetTrashFolderTotalsAsync(Guid[] directoryIds,
        CancellationToken ct)
    {
        if (directoryIds.Length == 0) return [];

        // UNION rather than UNION ALL drops repeated rows, so a broken parent cycle ends the walk
        var totals = await context.Database.SqlQuery<TrashFolderTotals>($"""
                                                                         WITH RECURSIVE tree AS (
                                                                             SELECT "Id" AS "RootId", "Id", "DeletedAt"
                                                                             FROM "Directories"
                                                                             WHERE "Id" = ANY({directoryIds})

                                                                             UNION

                                                                             SELECT t."RootId", d."Id", d."DeletedAt"
                                                                             FROM "Directories" d
                                                                             JOIN tree t ON d."ParentId" = t."Id"
                                                                                        AND d."DeletedAt" = t."DeletedAt"
                                                                         )
                                                                         SELECT t."RootId" AS "DirectoryId",
                                                                                COUNT(f."Id")::int AS "FileCount",
                                                                                (COUNT(DISTINCT t."Id") - 1)::int AS "DirectoryCount",
                                                                                COALESCE(SUM(v."Size"), 0)::bigint AS "Size"
                                                                         FROM tree t
                                                                         LEFT JOIN "Files" f ON f."DirectoryId" = t."Id"
                                                                                            AND f."DeletedAt" = t."DeletedAt"
                                                                                            AND f."CurrentVersionId" IS NOT NULL
                                                                         LEFT JOIN "FileVersions" v ON v."Id" = f."CurrentVersionId"
                                                                         GROUP BY t."RootId"
                                                                         """)
            .ToListAsync(ct);

        return totals.ToDictionary(t => t.DirectoryId);
    }

    // GetDirectoryPathAsync stops at a deleted folder. Here those are the interesting ones.
    private async Task<Dictionary<Guid, IReadOnlyList<TrashPathPart>>> GetPathsWithTrashAsync(Guid[] directoryIds,
        Guid userId, CancellationToken ct)
    {
        if (directoryIds.Length == 0) return [];

        var rows = await context.Database.SqlQuery<TrashPathRow>($"""
                                                                  WITH RECURSIVE path AS (
                                                                      SELECT "Id" AS "LeafId", "Id", "Name", "ParentId",
                                                                             "DeletedAt", ARRAY["Id"] AS "Seen"
                                                                      FROM "Directories"
                                                                      WHERE "Id" = ANY({directoryIds})
                                                                        AND "OwnerId" = {userId}

                                                                      UNION ALL

                                                                      SELECT p."LeafId", d."Id", d."Name", d."ParentId",
                                                                             d."DeletedAt", p."Seen" || d."Id"
                                                                      FROM "Directories" d
                                                                      JOIN path p ON d."Id" = p."ParentId"
                                                                      WHERE NOT d."Id" = ANY(p."Seen")
                                                                  )
                                                                  SELECT "LeafId", "Id", "Name",
                                                                         "DeletedAt" IS NOT NULL AS "IsInTrash"
                                                                  FROM path
                                                                  ORDER BY "LeafId", cardinality("Seen") DESC
                                                                  """)
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.LeafId)
            .ToDictionary(
                g => g.Key,
                IReadOnlyList<TrashPathPart> (g) => g
                    .Select(r => new TrashPathPart { Id = r.Id, Name = r.Name, IsInTrash = r.IsInTrash })
                    .ToList());
    }
}
