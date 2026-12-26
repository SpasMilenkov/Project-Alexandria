using System.Linq.Expressions;
using Alexandria.Common.Config;
using Alexandria.Common.Repositories;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Autotag;
using Alexandria.Dto.Links;
using Alexandria.Dto.Tags;
using Alexandria.Repositories.Projections;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Repositories;

public class TagRepository(AlexandriaDbContext context) : ITagRepository
{
    private readonly DbSet<Tag> _tags = context.Tags;

    public async Task<Tag?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _tags.FindAsync(new object[] { id }, ct);
    }

    public async Task<Tag?> FirstOrDefaultAsync(Expression<Func<Tag, bool>> predicate, CancellationToken ct = default)
    {
        return await _tags.FirstOrDefaultAsync(predicate, ct);
    }

    public async Task<IEnumerable<Tag>> GetAllAsync(CancellationToken ct = default)
    {
        return await _tags.ToListAsync(ct);
    }

    public async Task<IEnumerable<Tag>> FindAsync(Expression<Func<Tag, bool>> predicate, CancellationToken ct = default)
    {
        return await _tags.Where(predicate).ToListAsync(ct);
    }

    public async Task<Tag> AddAsync(Tag entity, CancellationToken ct = default)
    {
        entity.CreatedAt = DateTime.UtcNow;
        var entry = await _tags.AddAsync(entity, ct);
        return entry.Entity;
    }

    public async Task<IEnumerable<Tag>> AddRangeAsync(IEnumerable<Tag> entities, CancellationToken ct = default)
    {
        var tagList = entities.ToList();
        var now = DateTime.UtcNow;

        foreach (var entity in tagList)
        {
            entity.CreatedAt = now;
        }

        await _tags.AddRangeAsync(tagList, ct);
        return tagList;
    }

    public void Update(Tag entity)
    {
        entity.UpdatedAt = DateTime.UtcNow;
        _tags.Update(entity);
    }

    public void Remove(Tag entity)
    {
        _tags.Remove(entity);
    }

    public void RemoveRange(IEnumerable<Tag> entities)
    {
        _tags.RemoveRange(entities);
    }

    public async Task<int> CountAsync(Expression<Func<Tag, bool>>? predicate = null, CancellationToken ct = default)
    {
        return predicate == null
            ? await _tags.CountAsync(ct)
            : await _tags.CountAsync(predicate, ct);
    }

    public async Task<bool> ExistsAsync(Expression<Func<Tag, bool>> predicate, CancellationToken ct = default)
    {
        return await _tags.AnyAsync(predicate, ct);
    }

    public async Task<Tag> CreateAsync(Tag tag, CancellationToken ct = default)
    {
        tag.CreatedAt = DateTime.UtcNow;
        var entry = await _tags.AddAsync(tag, ct);
        await context.SaveChangesAsync(ct);
        return entry.Entity;
    }

    public async Task<Tag> UpdateAsync(Tag tag, CancellationToken ct = default)
    {
        tag.UpdatedAt = DateTime.UtcNow;
        _tags.Update(tag);
        await context.SaveChangesAsync(ct);
        return tag;
    }

    // Additional methods specific to Tags
    public async Task<Tag?> GetByIdAndUserIdAsync(Guid userId, Guid tagId, CancellationToken ct = default)
    {
        return await _tags.FirstOrDefaultAsync(t => t.Id == tagId && t.OwnerId == userId && t.DeletedAt == null, ct);
    }

    public async Task<Tag?> GetByNameAndUserIdAsync(string name, Guid userId, CancellationToken ct = default)
    {
        return await _tags.FirstOrDefaultAsync(t => t.Name == name && t.OwnerId == userId, ct);
    }

    public async Task<IReadOnlyList<LinkTargetDto>> GetLinkTargetsAsync(IReadOnlyCollection<Guid> tagIds, Guid userId,
        CancellationToken ct = default)
    {
        var systemId = SystemConfig.SystemId;

        return await _tags
            .AsNoTracking()
            .Where(t => (t.OwnerId == userId || t.OwnerId == systemId) && t.DeletedAt == null &&
                        tagIds.Contains(t.Id))
            .Select(t => new LinkTargetDto
            {
                Kind = LinkTargetKind.Tag,
                Id = t.Id,
                State = LinkTargetState.Available,
                Name = t.Name,
                Color = t.Color,
            })
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<TagDto>> GetTagsWithFilesAsync(Guid userId, CancellationToken ct = default)
    {
        return await _tags
            .Where(t => t.OwnerId == userId)
            .Select(TagProjections.ToTagDto(SystemConfig.SystemId))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Builds the owner-scope predicate used by tag searches.
    /// </summary>
    public static Expression<Func<Tag, bool>> BuildOwnerScopeFilter(Guid? userId, OwnerScope scope, Guid systemId)
    {
        if (!userId.HasValue)
            return _ => true;

        return scope switch
        {
            OwnerScope.System => t => t.OwnerId == systemId,
            OwnerScope.All => t => t.OwnerId == userId.Value || t.OwnerId == systemId,
            _ => t => t.OwnerId == userId.Value
        };
    }

    public async Task<(IEnumerable<TagDto> Tags, int TotalCount)> FindTagsAsync(
        TagSearchQuery query,
        CancellationToken ct = default)
    {
        IQueryable<Tag> tagsQuery = _tags.Where(t => t.DeletedAt == null);

        if (query.ExcludeOnFile.HasValue)
        {
            tagsQuery = tagsQuery.Where(t => !t.FileTags!.Any(ft =>
                ft.FileId == query.ExcludeOnFile.Value && ft.Source != TagSource.Suppressed));
        }

        if (query.UserId.HasValue)
            tagsQuery = tagsQuery.Where(BuildOwnerScopeFilter(query.UserId, query.OwnerScope, SystemConfig.SystemId));

        if (query.CreatedBy.HasValue)
            tagsQuery = tagsQuery.Where(t => t.OwnerId == query.CreatedBy.Value);

        if (query.UpdatedBy.HasValue)
            tagsQuery = tagsQuery.Where(t => t.UpdatedBy == query.UpdatedBy);

        if (query.CreatedAfter.HasValue)
            tagsQuery = tagsQuery.Where(t => t.CreatedAt >= query.CreatedAfter.Value);

        if (query.CreatedBefore.HasValue)
            tagsQuery = tagsQuery.Where(t => t.CreatedAt <= query.CreatedBefore.Value);

        if (query.UpdatedAfter.HasValue && query.UpdatedAfter.Value != default)
            tagsQuery = tagsQuery.Where(t =>
                t.UpdatedAt.HasValue && t.UpdatedAt.Value >= query.UpdatedAfter.Value);

        if (query.UpdatedBefore.HasValue && query.UpdatedBefore.Value != default)
            tagsQuery = tagsQuery.Where(t =>
                t.UpdatedAt.HasValue && t.UpdatedAt.Value <= query.UpdatedBefore.Value);

        if (!string.IsNullOrWhiteSpace(query.NameContains))
        {
            // Case-insensitive contains (Postgres ILIKE), same as the file-name search.
            var namePattern = $"%{query.NameContains.Trim()}%";
            tagsQuery = tagsQuery.Where(d => EF.Functions.ILike(d.Name, namePattern));
        }

        if (query.HasFiles.HasValue)
        {
            tagsQuery = query.HasFiles.Value
                ? tagsQuery.Where(t => t.FileTags!.Any(ft => ft.Source != TagSource.Suppressed))
                : tagsQuery.Where(t => t.FileTags!.All(ft => ft.Source == TagSource.Suppressed));
        }

        var totalCount = await tagsQuery.CountAsync(ct);

        var tags = await tagsQuery
            .OrderByDescending(t => t.CreatedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(TagProjections.ToTagDto(SystemConfig.SystemId))
            .ToListAsync(ct);

        return (tags, totalCount);
    }

    public async Task<IReadOnlyList<Tag>> GetGenreTaxonomyAsync(CancellationToken ct = default)
    {
        return await SeededGenres().ToListAsync(ct);
    }

    public async Task<DateTime?> GetGenreTaxonomyChangedAtAsync(CancellationToken ct = default)
    {
        return await SeededGenres().MaxAsync(t => (DateTime?)(t.UpdatedAt ?? t.CreatedAt), ct);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetGenreParentNamesAsync(
        IReadOnlyCollection<string> labels,
        CancellationToken ct = default)
    {
        if (labels.Count == 0) return new Dictionary<string, string>();

        return await SeededGenres()
            .Where(t => labels.Contains(t.ExternalKey!) && t.Parent != null)
            .Select(t => new { Label = t.ExternalKey!, Parent = t.Parent!.Name })
            .ToDictionaryAsync(genre => genre.Label, genre => genre.Parent, ct);
    }

    private IQueryable<Tag> SeededGenres()
    {
        return _tags
            .AsNoTracking()
            .Where(t => t.ExternalKey != null && t.Facet == TagFacet.Genre && t.DeletedAt == null);
    }

    public async Task<IReadOnlyList<Guid>> GetFilesWithOutdatedGenreTagsAsync(CancellationToken ct = default)
    {
        var analysisGenres = context.FileTags
            .AsNoTracking()
            .Where(ft => ft.Source == TagSource.Auto
                         && ft.Tag.Facet == TagFacet.Genre
                         && ft.File.DeletedAt == null);

        // A parent with a subgenre of the same name can stand alone, because that subgenre is
        // never tagged
        var parentsWithoutSubgenre = analysisGenres
            .Where(ft => ft.Tag.ParentId == null
                         && !ft.Tag.Children!.Any(child => child.Name == ft.Tag.Name)
                         && !ft.File.FileTags.Any(other => other.Tag.ParentId == ft.TagId))
            .Select(ft => ft.FileId);

        var subgenresWithoutParent = analysisGenres
            .Where(ft => ft.Tag.ParentId != null
                         && !ft.File.FileTags.Any(other => other.TagId == ft.Tag.ParentId))
            .Select(ft => ft.FileId);

        // The sync keeps a repeated name when the user removed the parent, so those files would be
        // listed forever
        var repeatedNames = analysisGenres
            .Where(ft => ft.Tag.ParentId != null
                         && ft.Tag.Name == ft.Tag.Parent!.Name
                         && !ft.File.FileTags.Any(other => other.TagId == ft.Tag.ParentId
                                                           && other.Source == TagSource.Suppressed))
            .Select(ft => ft.FileId);

        return await parentsWithoutSubgenre
            .Union(subgenresWithoutParent)
            .Union(repeatedNames)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EmbeddedGenre>> GetEmbeddedGenresAsync(CancellationToken ct = default)
    {
        return await context.MediaMetadata
            .AsNoTracking()
            .Where(m => m.Genre != null && m.Genre != "" && m.File!.DeletedAt == null)
            .Select(m => new { m.Genre, m.File!.MimeType })
            .Distinct()
            .Select(g => new EmbeddedGenre { Genre = g.Genre!, MimeType = g.MimeType })
            .ToListAsync(ct);
    }

    public async Task ReplaceEmbeddedGenreTagsAsync(Guid fileId, IReadOnlyCollection<Guid> tagIds,
        CancellationToken ct = default)
    {
        var ids = tagIds.ToArray();
        var now = DateTime.UtcNow;

        var stale = context.FileTags
            .Where(ft => ft.FileId == fileId
                         && ft.Source == TagSource.FileMetadata
                         && ft.Tag.Facet == TagFacet.Genre
                         && !ids.AsEnumerable().Contains(ft.TagId));

        // A confidence means audio analysis found the tag too, so it stays as an analysis tag
        await stale
            .Where(ft => ft.Confidence != null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(ft => ft.Source, TagSource.Auto)
                .SetProperty(ft => ft.UpdatedAt, now), ct);

        await stale.ExecuteDeleteAsync(ct);

        if (ids.Length == 0) return;

        // Audio analysis can tag the same file at the same moment, so the database settles duplicates
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "FileTags" ("Id", "FileId", "TagId", "Source", "CreatedAt")
            SELECT gen_random_uuid(), {fileId}, tag_id, 'FileMetadata', {now}
            FROM unnest({ids}) AS tag_id
            ON CONFLICT ("FileId", "TagId") DO UPDATE
            SET "Source" = EXCLUDED."Source", "UpdatedAt" = EXCLUDED."CreatedAt"
            WHERE "FileTags"."Source" IN ('Auto', 'FileName')
            """, ct);
    }

    public async Task<int> ReconcileEmbeddedGenreTagsAsync(IReadOnlyCollection<EmbeddedGenre> genres,
        IReadOnlyCollection<EmbeddedGenreMatch> matches, CancellationToken ct = default)
    {
        var knownGenres = genres.Select(g => g.Genre).ToArray();
        var knownMimeTypes = genres.Select(g => g.MimeType).ToArray();
        var matchGenres = matches.Select(m => m.Genre).ToArray();
        var matchMimeTypes = matches.Select(m => m.MimeType).ToArray();
        var matchTagIds = matches.Select(m => m.TagId).ToArray();
        var now = DateTime.UtcNow;

        // Only genre texts in the list are judged. A file saved with a new one in the meantime was
        // tagged by its own job. The source is checked again on the row being changed, because the
        // user may have removed the tag since it was selected.
        var removed = await context.Database.SqlQuery<int>($"""
            WITH stale AS (
                SELECT ft."Id", ft."Confidence"
                FROM unnest({knownGenres}, {knownMimeTypes}) AS known(genre, mime_type)
                JOIN "MediaMetadata" m ON m."Genre" = known.genre
                JOIN "Files" f ON f."Id" = m."FileId" AND f."MimeType" = known.mime_type
                JOIN "FileTags" ft ON ft."FileId" = f."Id" AND ft."Source" = 'FileMetadata'
                JOIN "Tags" t ON t."Id" = ft."TagId" AND t."Facet" = 'Genre'
                WHERE f."DeletedAt" IS NULL
                  AND NOT EXISTS (
                      SELECT 1
                      FROM unnest({matchGenres}, {matchMimeTypes}, {matchTagIds}) AS matched(genre, mime_type, tag_id)
                      WHERE matched.genre = known.genre
                        AND matched.mime_type = known.mime_type
                        AND matched.tag_id = ft."TagId")
            ),
            returned_to_analysis AS (
                UPDATE "FileTags" ft
                SET "Source" = 'Auto', "UpdatedAt" = {now}
                FROM stale
                WHERE ft."Id" = stale."Id" AND ft."Source" = 'FileMetadata' AND stale."Confidence" IS NOT NULL
                RETURNING ft."Id"
            ),
            deleted AS (
                DELETE FROM "FileTags" ft
                USING stale
                WHERE ft."Id" = stale."Id" AND ft."Source" = 'FileMetadata' AND stale."Confidence" IS NULL
                RETURNING ft."Id"
            )
            SELECT ((SELECT count(*) FROM returned_to_analysis) + (SELECT count(*) FROM deleted))::int AS "Value"
            """).ToListAsync(ct);

        // DISTINCT because an upsert fails when it meets the same row twice
        var added = await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "FileTags" ("Id", "FileId", "TagId", "Source", "CreatedAt")
            SELECT gen_random_uuid(), wanted.file_id, wanted.tag_id, 'FileMetadata', {now}
            FROM (
                SELECT DISTINCT f."Id" AS file_id, matched.tag_id
                FROM unnest({matchGenres}, {matchMimeTypes}, {matchTagIds}) AS matched(genre, mime_type, tag_id)
                JOIN "MediaMetadata" m ON m."Genre" = matched.genre
                JOIN "Files" f ON f."Id" = m."FileId" AND f."MimeType" = matched.mime_type
                WHERE f."DeletedAt" IS NULL
            ) AS wanted
            ON CONFLICT ("FileId", "TagId") DO UPDATE
            SET "Source" = EXCLUDED."Source", "UpdatedAt" = EXCLUDED."CreatedAt"
            WHERE "FileTags"."Source" IN ('Auto', 'FileName')
            """, ct);

        return removed.Single() + added;
    }
}