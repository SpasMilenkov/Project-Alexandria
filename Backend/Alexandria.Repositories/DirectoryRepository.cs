using System.Linq.Expressions;
using Alexandria.Common.Exceptions.Directories;
using Alexandria.Common.Repositories;
using Alexandria.Data.Context;
using Alexandria.Data.Context.Functions;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Directories;
using Alexandria.Dto.Files;
using Alexandria.Dto.Links;
using Alexandria.Repositories.Projections;
using Alexandria.Repositories.Search;
using Microsoft.EntityFrameworkCore;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;
using DirectoryNotFoundException = Alexandria.Common.Exceptions.Directories.DirectoryNotFoundException;

namespace Alexandria.Repositories;

public class DirectoryRepository(AlexandriaDbContext context) : IDirectoryRepository
{
    public async Task<Directory?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Directories
            .FirstOrDefaultAsync(d => d.Id == id && d.DeletedAt == null, ct);
    }

    public async Task<Directory?> GetDirectoryMetadataAsync(Guid id, Guid ownerId, CancellationToken ct = default)
    {
        return await context.Directories
            .AsNoTracking()
            .Include(d => d.Owner)
            .FirstOrDefaultAsync(d =>
                d.Id == id && d.OwnerId == ownerId && d.DeletedAt == null, ct);
    }

    public async Task<IReadOnlyList<LinkTargetDto>> GetLinkTargetsAsync(IReadOnlyCollection<Guid> directoryIds,
        Guid userId, CancellationToken ct = default)
    {
        return await context.Directories
            .AsNoTracking()
            .Where(d => d.OwnerId == userId && directoryIds.Contains(d.Id))
            .Select(d => new LinkTargetDto
            {
                Kind = LinkTargetKind.Folder,
                Id = d.Id,
                State = d.DeletedAt == null ? LinkTargetState.Available : LinkTargetState.Trashed,
                Name = d.Name,
            })
            .ToListAsync(ct);
    }

    public async Task<Dictionary<Guid, long>> GetTreeSizesAsync(IReadOnlyCollection<Guid> directoryIds,
        CancellationToken ct = default)
    {
        if (directoryIds.Count == 0)
            return [];

        return await context.Directories
            .AsNoTracking()
            .Where(d => directoryIds.Contains(d.Id))
            .Select(d => new { d.Id, Size = DatabaseFunctions.DirectoryTreeSize(d.Id) })
            .ToDictionaryAsync(x => x.Id, x => x.Size, ct);
    }

    public async Task<Directory?> FirstOrDefaultAsync(Expression<Func<Directory, bool>> predicate,
        CancellationToken ct = default)
    {
        return await context.Directories
            .FirstOrDefaultAsync(predicate, ct);
    }

    public async Task<IEnumerable<Directory>> GetAllAsync(CancellationToken ct = default)
    {
        return await context.Directories
            .AsSplitQuery()
            .AsNoTracking()
            .Include(d => d.Parent)
            .Include(d => d.Children)
            .Include(d => d.Owner)
            .Where(d => d.DeletedAt == null)
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<Directory>> FindAsync(Expression<Func<Directory, bool>> predicate,
        CancellationToken ct = default)
    {
        return await context.Directories
            .AsSplitQuery()
            .Include(d => d.Parent)
            .Include(d => d.Children)
            .Include(d => d.Owner)
            .Where(predicate)
            .ToListAsync(ct);
    }

    public async Task<Directory> AddAsync(Directory entity, CancellationToken ct = default)
    {
        entity.CreatedAt = DateTime.UtcNow;
        await context.Directories.AddAsync(entity, ct);
        await context.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<IEnumerable<Directory>> AddRangeAsync(IEnumerable<Directory> entities,
        CancellationToken ct = default)
    {
        var directories = entities.ToList();
        var now = DateTime.UtcNow;

        foreach (var dir in directories)
        {
            dir.CreatedAt = now;
        }

        await context.Directories.AddRangeAsync(directories, ct);
        await context.SaveChangesAsync(ct);
        return directories;
    }

    public void Update(Directory entity)
    {
        entity.UpdatedAt = DateTime.UtcNow;
        context.Directories.Update(entity);
        context.SaveChanges();
    }

    public void Remove(Directory entity)
    {
        entity.DeletedAt = DateTime.UtcNow;
        context.Directories.Update(entity);
        context.SaveChanges();
    }

    public void RemoveRange(IEnumerable<Directory> entities)
    {
        var now = DateTime.UtcNow;
        var directories = entities.ToList();

        foreach (var dir in directories)
        {
            dir.DeletedAt = now;
        }

        context.Directories.UpdateRange(directories);
        context.SaveChanges();
    }

    public async Task<int> CountAsync(Expression<Func<Directory, bool>>? predicate = null,
        CancellationToken ct = default)
    {
        if (predicate == null)
        {
            return await context.Directories
                .Where(d => d.DeletedAt == null)
                .CountAsync(ct);
        }

        return await context.Directories
            .Where(predicate)
            .CountAsync(ct);
    }

    public async Task<bool> ExistsAsync(Expression<Func<Directory, bool>> predicate, CancellationToken ct = default)
    {
        return await context.Directories.AnyAsync(predicate, ct);
    }

    public async Task<IEnumerable<Directory>> GetAllSubDirectoriesAsync(Guid directoryId,
        CancellationToken ct = default)
    {
        var allDirectories = new List<Directory>();
        var directoriesToProcess = new Queue<Guid>();
        directoriesToProcess.Enqueue(directoryId);

        while (directoriesToProcess.Count > 0)
        {
            var currentId = directoriesToProcess.Dequeue();
            var children = await context.Directories
                .Include(d => d.Owner)
                .Where(d => d.ParentId == currentId && d.DeletedAt == null)
                .ToListAsync(ct);

            foreach (var child in children)
            {
                allDirectories.Add(child);
                directoriesToProcess.Enqueue(child.Id);
            }
        }

        return allDirectories;
    }

    public async Task<IReadOnlyList<DirectoryTreeNode>> GetSubtreeAsync(IReadOnlyCollection<Guid> rootIds,
        CancellationToken ct = default)
    {
        if (rootIds.Count == 0) return [];

        var roots = rootIds.ToArray();

        // UNION rather than UNION ALL drops repeated rows, so a broken parent cycle ends the walk
        return await context.Database.SqlQuery<DirectoryTreeNode>($"""
                                                                   WITH RECURSIVE subtree AS (
                                                                       SELECT "Id", "ParentId"
                                                                       FROM "Directories"
                                                                       WHERE "Id" = ANY({roots})
                                                                         AND "DeletedAt" IS NULL

                                                                       UNION

                                                                       SELECT d."Id", d."ParentId"
                                                                       FROM "Directories" d
                                                                       JOIN subtree s ON d."ParentId" = s."Id"
                                                                       WHERE d."DeletedAt" IS NULL
                                                                   )
                                                                   SELECT "Id", "ParentId"
                                                                   FROM subtree
                                                                   """)
            .ToListAsync(ct);
    }

    public async Task<PaginatedResult<DirectorySummaryDto>> GetSubdirectoriesAsync(Guid parentDirectoryId,
        Guid userId,
        int currentPage = 1,
        int pageSize = 25,
        SortDirection sortDirection = SortDirection.Asc,
        SortBy sortBy = SortBy.Name,
        CancellationToken ct = default)
    {
        var dbQuery = context.Directories.AsQueryable();

        dbQuery = dbQuery.Where(d => d.ParentId == parentDirectoryId && d.OwnerId == userId && d.DeletedAt == null);

        dbQuery = sortBy switch
        {
            SortBy.Name => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.Name)
                : dbQuery.OrderByDescending(d => d.Name),

            SortBy.CreatedAt => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.CreatedAt)
                : dbQuery.OrderByDescending(d => d.CreatedAt),

            SortBy.UpdatedAt => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.UpdatedAt)
                : dbQuery.OrderByDescending(d => d.UpdatedAt),

            _ => dbQuery.OrderBy(d => d.Name)
        };

        var totalCount = await dbQuery.CountAsync(ct);

        var result = await dbQuery
            .AsNoTracking()
            .Skip((currentPage - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new DirectorySummaryDto(
                d.Id, d.Name, d.ParentId, d.CreatedAt, d.UpdatedAt, new UserDto
                {
                    Id = d.OwnerId,
                    Name = d.Owner.Name,
                    Email = d.Owner.Email
                }, d.IsStarred, DatabaseFunctions.DirectoryTreeSize(d.Id), d.SystemKind))
            .ToListAsync(cancellationToken: ct);

        return new PaginatedResult<DirectorySummaryDto>
        {
            Items = result,
            CurrentPage = currentPage,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };
    }

    public async Task<IEnumerable<File>> GetAllFilesInDirectoryAsync(Guid directoryId,
        bool includeSubdirectories = false, CancellationToken ct = default)
    {
        if (!includeSubdirectories)
        {
            return await context.Files
                .Where(f => f.DirectoryId == directoryId && f.DeletedAt == null)
                .ToListAsync(ct);
        }

        var directoryIds = new List<Guid> { directoryId };
        var subdirectories = await GetAllSubDirectoriesAsync(directoryId, ct);
        directoryIds.AddRange(subdirectories.Select(d => d.Id));

        return await context.Files
            .Where(f => directoryIds.Contains(f.DirectoryId ?? Guid.Empty) && f.DeletedAt == null)
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<Directory>> GetUserDirectoriesAsync(Guid ownerId,
        Guid? parentId = null,
        CancellationToken ct = default)
    {
        return await context.Directories
            .Where(d => d.OwnerId == ownerId && d.ParentId == parentId && d.DeletedAt == null)
            .ToListAsync(cancellationToken: ct);
    }

    public Task<List<Directory>> GetSubDirectoriesAsync(Guid directoryId, CancellationToken ct = default)
    {
        return context.Directories
            .Where(d => d.ParentId == directoryId && d.DeletedAt == null)
            .ToListAsync(ct);
    }

    public async Task<PaginatedResult<DirectorySummaryDto>> FindDirectoryAsync(Guid userId, DirectorySearchQuery query,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(query.CurrentPage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.PageSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.PageSize, 100);

        var terms = SearchTerms.ParseOptional(query.NameContains);

        // Text made only of separators has no words to match, so nothing can rank.
        if (terms is { IsEmpty: true })
        {
            return new PaginatedResult<DirectorySummaryDto>
            {
                Items = [],
                TotalCount = 0,
                CurrentPage = query.CurrentPage,
                PageSize = query.PageSize,
                TotalPages = 0
            };
        }

        // Users only see their own directories until sharing between users exists.
        var dbQuery = context.Directories.AsNoTracking().Where(d => d.OwnerId == userId);

        if (query.IsDeleted)
            dbQuery = dbQuery.Where(d => d.DeletedAt != null);
        else
            dbQuery = dbQuery.Where(d => d.DeletedAt == null);

        if (query.IsStarred)
            dbQuery = dbQuery.Where(d => d.IsStarred);

        dbQuery = dbQuery
            .WhereCreatedWithin(query.CreatedAfter, query.CreatedBefore)
            .WhereUpdatedWithin(query.UpdatedAfter, query.UpdatedBefore)
            .WhereDeletedWithin(query.DeletedAfter, query.DeletedBefore);

        if (query.ParentDirectoryId.HasValue)
            dbQuery = dbQuery.Where(d => d.ParentId == query.ParentDirectoryId.Value);

        if (query.HasFiles == true)
            dbQuery = dbQuery.Where(d => d.Files!.Any());
        else if (query.HasFiles == false)
            dbQuery = dbQuery.Where(d => d.Files!.Any());

        if (query.HasSubdirectories == true)
            dbQuery = dbQuery.Where(d => d.Children!.Any());
        else if (query.HasSubdirectories == false)
            dbQuery = dbQuery.Where(d => !d.Children!.Any());

        IOrderedQueryable<Directory> ordered;

        if (terms is null)
        {
            ordered = dbQuery.OrderByRequested(query.SortBy, query.SortDirection);
        }
        else
        {
            dbQuery = dbQuery.WhereNameMatches(terms);
            ordered = dbQuery.OrderByNameRelevance(terms);
        }

        var totalCount = await dbQuery.CountAsync(ct);

        var items = await ordered
            .Skip(query.CurrentPage * query.PageSize)
            .Take(query.PageSize)
            .Select(d => new DirectorySummaryDto
            (
                d.Id,
                d.Name,
                d.ParentId,
                d.CreatedAt,
                d.UpdatedAt,
                new UserDto
                {
                    Id = d.Owner.Id,
                    Email = d.Owner.Email,
                    Name = d.Owner.Name
                },
                d.IsStarred,
                DatabaseFunctions.DirectoryTreeSize(d.Id),
                d.SystemKind
            ))
            .ToListAsync(ct);

        return new PaginatedResult<DirectorySummaryDto>
        {
            Items = items,
            TotalCount = totalCount,
            CurrentPage = query.CurrentPage,
            PageSize = query.PageSize,
            TotalPages = (int)Math.Ceiling(totalCount / (double)query.PageSize)
        };
    }

    public async Task<PaginatedResult<DirectorySummaryDto>> GetRootDirectoriesAsync(
        Guid ownerId,
        int page = 1,
        int pageSize = 25,
        SortBy sortBy = SortBy.Name,
        SortDirection sortDirection = SortDirection.Asc,
        CancellationToken ct = default)
    {
        var dbQuery = context.Directories
            .AsNoTracking()
            .Where(d => d.ParentId == null && d.OwnerId == ownerId && d.DeletedAt == null);

        dbQuery = sortBy switch
        {
            SortBy.Name => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.Name)
                : dbQuery.OrderByDescending(d => d.Name),

            SortBy.CreatedAt => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.CreatedAt)
                : dbQuery.OrderByDescending(d => d.CreatedAt),

            SortBy.UpdatedAt => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.UpdatedAt)
                : dbQuery.OrderByDescending(d => d.UpdatedAt),

            _ => dbQuery.OrderBy(d => d.Name)
        };

        var totalCount = await dbQuery.CountAsync(ct);

        var directories = await dbQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new DirectorySummaryDto(
                d.Id,
                d.Name,
                d.ParentId,
                d.CreatedAt,
                d.UpdatedAt,
                new UserDto
                {
                    Id = d.Owner.Id,
                    Email = d.Owner.Email,
                    Name = d.Owner.Name
                }, d.IsStarred, DatabaseFunctions.DirectoryTreeSize(d.Id), d.SystemKind))
            .ToListAsync(ct);

        return new PaginatedResult<DirectorySummaryDto>
        {
            Items = directories,
            TotalCount = totalCount,
            CurrentPage = page,
            PageSize = pageSize,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };
    }

    public async Task<PaginatedResult<FileResult>> GetRootFilesAsync(
        Guid ownerId,
        int page = 1,
        int pageSize = 25,
        SortBy sortBy = SortBy.Name,
        SortDirection sortDirection = SortDirection.Asc,
        CancellationToken ct = default)
    {
        var dbQuery = context.Files
            .AsNoTracking()
            .Where(f => f.DirectoryId == null && f.OwnerId == ownerId && f.DeletedAt == null);

        dbQuery = sortBy switch
        {
            SortBy.Name => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.Name)
                : dbQuery.OrderByDescending(d => d.Name),

            SortBy.CreatedAt => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.CreatedAt)
                : dbQuery.OrderByDescending(d => d.CreatedAt),

            SortBy.UpdatedAt => sortDirection == SortDirection.Asc
                ? dbQuery.OrderBy(d => d.UpdatedAt)
                : dbQuery.OrderByDescending(d => d.UpdatedAt),

            _ => dbQuery.OrderBy(d => d.Name)
        };

        var totalCount = await dbQuery.CountAsync(ct);

        var files = await dbQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(FileProjections.ToFileResult)
            .ToListAsync(ct);

        return new PaginatedResult<FileResult>
        {
            Items = files,
            TotalCount = totalCount,
            CurrentPage = page,
            PageSize = pageSize,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };
    }

    public async Task<List<PathPartDto>> GetDirectoryPathAsync(Guid directoryId, CancellationToken ct = default)
    {
        return await context.Database.SqlQuery<PathPartDto>($"""
                                                             WITH RECURSIVE path AS (
                                                                 SELECT "Id", "Name", "ParentId", 0 AS "Depth"
                                                                 FROM "Directories"
                                                                 WHERE "Id" = {directoryId}
                                                                   AND "DeletedAt" IS NULL

                                                                 UNION ALL

                                                                 SELECT d."Id", d."Name", d."ParentId", p."Depth" + 1
                                                                 FROM "Directories" d
                                                                 JOIN path p ON d."Id" = p."ParentId"
                                                                 WHERE d."DeletedAt" IS NULL
                                                             )
                                                             SELECT "Id", "Name"
                                                             FROM path
                                                             ORDER BY "Depth" DESC
                                                             """)
            .ToListAsync(ct);
    }

    private static string ResolveNameDuplicate(HashSet<string> names, string directoryName)
    {
        var newName = directoryName + "Copy";

        if (!names.Contains(newName)) return newName;
        var counter = 2;

        while (names.Contains(newName))
        {
            newName = directoryName + $"({counter})";
            counter++;
        }

        return newName;
    }

    public async Task<bool> SetDirectoryFavoriteAsync(Guid directoryId, Guid userId, bool isStarred,
        CancellationToken ct = default)
    {
        var affected = await context.Directories
            .Where(d => d.Id == directoryId && d.OwnerId == userId && d.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.IsStarred, isStarred), ct);

        return affected == 1;
    }

    public async Task CopyDirectoryAsync(Guid directoryId, Guid? destinationId, Guid userId,
        CancellationToken ct = default)
    {
        var dir = await context.Directories
            .Where(d => d.Id == directoryId && d.OwnerId == userId && d.DeletedAt == null)
            .FirstOrDefaultAsync(ct);

        if (dir is null) throw new DirectoryNotFoundException(directoryId);

        var existingDirNames = await context.Directories
            .Where(d => d.ParentId == destinationId && d.OwnerId == userId && d.DeletedAt == null)
            .Select(d => d.Name)
            .ToHashSetAsync(ct);

        // Stopping at a trashed folder leaves out everything under it too, so its files are never
        // copied back out of the trash as live ones
        var directories = await context.Directories.FromSqlInterpolated(
                $"""
                 WITH RECURSIVE RecursiveDirs AS (
                     SELECT d.*, ARRAY[d."Id"] AS path
                     FROM "Directories" d
                     WHERE d."Id" = {directoryId}
                       AND d."OwnerId" = {userId}
                       AND d."DeletedAt" IS NULL

                     UNION ALL

                     SELECT d.*, rd.path || d."Id"
                     FROM "Directories" d
                     JOIN RecursiveDirs rd ON d."ParentId" = rd."Id"
                     WHERE NOT d."Id" = ANY(rd.path)
                       AND d."DeletedAt" IS NULL
                 )
                 SELECT
                     "Id", "Name", "NormalizedName", "SearchVector",
                     "ParentId", "CreatedAt", "UpdatedAt", "DeletedAt", "IsStarred",
                     "UpdatedBy", "OwnerId", "DirectFilesSize", "SystemKind"
                 FROM RecursiveDirs;
                 """)
            .AsNoTracking()
            .ToListAsync(ct);

        var dirIds = directories.Select(d => d.Id).ToList();

        var files = await context.Files
            // A file without a current version is an upload that never finished, so there's nothing to copy
            .Where(f => f.DirectoryId != null && dirIds.Contains(f.DirectoryId ?? Guid.Empty) && f.OwnerId == userId
                        && f.DeletedAt == null && f.CurrentVersionId != null)
            .Select(f => new
            {
                f.Id,
                f.Name,
                f.MimeType,
                f.DirectoryId,
                Version = new
                {
                    f.CurrentVersion.ContentObjectId,
                    f.CurrentVersion.Size,
                    f.CurrentVersion.MimeType,
                    f.CurrentVersion.ContentHash,
                    f.CurrentVersion.IsEncrypted,
                    f.CurrentVersion.EncryptionIv,
                    f.CurrentVersion.EncryptionSalt,
                    f.CurrentVersion.IntegrityTag,
                    f.CurrentVersion.EncryptionHint,
                    f.CurrentVersion.KdfVersion,
                    f.CurrentVersion.IterationCount
                }
            })
            .ToListAsync(ct);

        var dirMap = directories.ToDictionary(d => d.Id, _ => Guid.NewGuid());
        var now = DateTime.UtcNow;

        var newDirectories = directories.Select(d => new Directory
        {
            Id = dirMap[d.Id],
            Name = d.Id == directoryId
                ? ResolveNameDuplicate(existingDirNames, d.Name)
                : d.Name,
            ParentId = d.Id == directoryId
                ? destinationId
                : dirMap[d.ParentId!.Value],
            CreatedAt = now,
            OwnerId = userId
        }).ToList();

        var newFiles = new List<File>();
        var newVersions = new List<FileVersion>();

        foreach (var f in files)
        {
            var fileId = Guid.NewGuid();
            var versionId = Guid.NewGuid();

            newFiles.Add(new File
            {
                Id = fileId,
                Name = f.Name,
                MimeType = f.MimeType,
                DirectoryId = dirMap[f.DirectoryId!.Value],
                OwnerId = userId,
                CreatedAt = now,
                UpdatedBy = userId,
                CurrentVersionId = null // ← set after versions are inserted
            });

            newVersions.Add(new FileVersion
            {
                Id = versionId,
                FileId = fileId,
                ContentObjectId = f.Version.ContentObjectId,
                ContentHash = f.Version.ContentHash,
                Size = f.Version.Size,
                MimeType = f.Version.MimeType,
                VersionNumber = 1,
                CreatedAt = now,
                CreatedBy = userId,
                // The copy shares the source's stored bytes, so it needs the same key material
                // to decrypt them
                IsEncrypted = f.Version.IsEncrypted,
                EncryptionIv = f.Version.EncryptionIv,
                EncryptionSalt = f.Version.EncryptionSalt,
                IntegrityTag = f.Version.IntegrityTag,
                EncryptionHint = f.Version.EncryptionHint,
                KdfVersion = f.Version.KdfVersion,
                IterationCount = f.Version.IterationCount
            });
        }

        var existingTransaction = context.Database.CurrentTransaction;
        await using var tx = existingTransaction is null
            ? await context.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            // 1. Insert directories
            context.Directories.AddRange(newDirectories);
            await context.SaveChangesAsync(ct);

            // 2. Insert files (CurrentVersionId = null) + versions — no circular dependency
            context.Files.AddRange(newFiles);
            context.FileVersions.AddRange(newVersions);
            await context.SaveChangesAsync(ct);

            // 3. Wire up CurrentVersionId and update
            var versionLookup = newVersions.ToDictionary(v => v.FileId, v => v.Id);
            foreach (var file in newFiles)
                file.CurrentVersionId = versionLookup[file.Id];

            await context.SaveChangesAsync(ct);

            if (tx is not null)
                await tx.CommitAsync(ct);
        }
        catch
        {
            if (tx is not null)
                await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task MoveDirectoriesAsync(Guid[] ids, Guid? destinationId, Guid userId, CancellationToken ct = default)
    {
        // 1. Validation: Only run if moving to a specific folder.
        // If destinationId is null, we skip this as 'Root' always exists.
        if (destinationId.HasValue)
        {
            _ = await context.Directories.AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == destinationId && d.OwnerId == userId, ct)
                ?? throw new InvalidDirectoryDestinationException(destinationId.Value);
        }

        // 2. The Unified Query
        var rowsAffected = await context.Database.ExecuteSqlInterpolatedAsync($"""
                                                                               WITH RECURSIVE subtree AS (
                                                                                   SELECT "Id"
                                                                                   FROM "Directories"
                                                                                   WHERE "Id" = ANY({ids})
                                                                                     AND "OwnerId" = {userId}
                                                                                     AND "DeletedAt" IS NULL

                                                                                   UNION ALL

                                                                                   SELECT d."Id"
                                                                                   FROM "Directories" d
                                                                                   JOIN subtree s ON d."ParentId" = s."Id"
                                                                                   WHERE d."DeletedAt" IS NULL
                                                                               )
                                                                               UPDATE "Directories"
                                                                               SET
                                                                                   "ParentId" = {destinationId}::uuid,
                                                                                   "UpdatedAt" = NOW(),
                                                                                   "UpdatedBy" = {userId}
                                                                               WHERE "Id" = ANY({ids})
                                                                                 AND "OwnerId" = {userId}
                                                                                 AND "DeletedAt" IS NULL
                                                                                 AND (
                                                                                     {destinationId}::uuid IS NULL
                                                                                     OR
                                                                                     NOT EXISTS (SELECT 1 FROM subtree WHERE "Id" = {destinationId}::uuid)
                                                                                 )
                                                                               """, ct);

        if (rowsAffected == 0)
            throw new DirectoryMoveException(ids, destinationId);
    }

    public async Task<int> RestoreDirectoriesAsync(
        Guid[] ids,
        Guid userId,
        CancellationToken ct = default)
    {
        var rowsAffected = await context.Database.ExecuteSqlInterpolatedAsync($"""
                                                                               WITH RECURSIVE subtree AS (
                                                                                   -- Root directories (must be within 30 days)
                                                                                   SELECT "Id"
                                                                                   FROM "Directories"
                                                                                   WHERE "Id" = ANY({ids})
                                                                                     AND "OwnerId" = {userId}
                                                                                     AND "DeletedAt" IS NOT NULL
                                                                                     AND "DeletedAt" > NOW() - INTERVAL '30 days'
                                                                                   UNION ALL
                                                                                   -- All children recursively (also within 30 days)
                                                                                   SELECT d."Id"
                                                                                   FROM "Directories" d
                                                                                   JOIN subtree s ON d."ParentId" = s."Id"
                                                                                   WHERE d."DeletedAt" IS NOT NULL
                                                                                     AND d."DeletedAt" > NOW() - INTERVAL '30 days'
                                                                               ),
                                                                               restored_directories AS (
                                                                                   UPDATE "Directories"
                                                                                   SET
                                                                                       "DeletedAt" = NULL,
                                                                                       "UpdatedAt" = NOW(),
                                                                                       "UpdatedBy" = {userId}
                                                                                   WHERE "Id" IN (SELECT "Id" FROM subtree)
                                                                                   RETURNING "Id"
                                                                               ),
                                                                               restored_files AS (
                                                                                   UPDATE "Files"
                                                                                   SET
                                                                                       "DeletedAt" = NULL,
                                                                                       "UpdatedAt" = NOW(),
                                                                                       "UpdatedBy" = {userId}
                                                                                   WHERE "DirectoryId" IN (SELECT "Id" FROM subtree)
                                                                                     AND "OwnerId" = {userId}
                                                                                     AND "DeletedAt" IS NOT NULL
                                                                                     AND "DeletedAt" > NOW() - INTERVAL '30 days'
                                                                                   RETURNING "Id"
                                                                               ),
                                                                               restored_versions AS (
                                                                                   UPDATE "FileVersions"
                                                                                   SET
                                                                                       "DeletedAt" = NULL,
                                                                                       "UpdatedAt" = NOW(),
                                                                                       "UpdatedBy" = {userId}
                                                                                   WHERE "FileId" IN (SELECT "Id" FROM restored_files)
                                                                                     AND "DeletedAt" IS NOT NULL
                                                                                     AND "DeletedAt" > NOW() - INTERVAL '30 days'
                                                                                   RETURNING "Id"
                                                                               )
                                                                               SELECT
                                                                                   (SELECT COUNT(*) FROM restored_directories) +
                                                                                   (SELECT COUNT(*) FROM restored_files) +
                                                                                   (SELECT COUNT(*) FROM restored_versions)
                                                                               """, ct);

        return rowsAffected == 0 ? throw new DirectoryRestoreException(ids) : rowsAffected;
    }

    public async Task<int> DeleteDirectoryTreeAsync(Guid directoryId, Guid userId, CancellationToken ct = default)
    {
        var rowsAffected = await context.Database.ExecuteSqlInterpolatedAsync($$"""
                                                                                WITH RECURSIVE subtree AS (
                                                                                    SELECT "Id"
                                                                                    FROM "Directories"
                                                                                    WHERE "Id" = {{directoryId}}
                                                                                      AND "OwnerId" = {{userId}}
                                                                                      AND "DeletedAt" IS NULL

                                                                                    UNION ALL

                                                                                    SELECT d."Id"
                                                                                    FROM "Directories" d
                                                                                    JOIN subtree s ON d."ParentId" = s."Id"
                                                                                    WHERE d."DeletedAt" IS NULL
                                                                                ),
                                                                                deleted_directories AS (
                                                                                    UPDATE "Directories"
                                                                                    SET
                                                                                        "DeletedAt" = NOW(),
                                                                                        "UpdatedAt" = NOW(),
                                                                                        "UpdatedBy" = {{userId}}
                                                                                    WHERE "Id" IN (SELECT "Id" FROM subtree)
                                                                                    RETURNING "Id"
                                                                                ),
                                                                                deleted_files AS (
                                                                                    UPDATE "Files"
                                                                                    SET
                                                                                        "DeletedAt" = NOW(),
                                                                                        "UpdatedAt" = NOW(),
                                                                                        "UpdatedBy" = {{userId}}
                                                                                    WHERE "DirectoryId" IN (SELECT "Id" FROM subtree)
                                                                                      AND "OwnerId" = {{userId}}
                                                                                      AND "DeletedAt" IS NULL
                                                                                    RETURNING "Id"
                                                                                ),
                                                                                deleted_versions AS (
                                                                                    UPDATE "FileVersions"
                                                                                    SET
                                                                                        "DeletedAt" = NOW(),
                                                                                        "UpdatedAt" = NOW(),
                                                                                        "UpdatedBy" = {{userId}}
                                                                                    WHERE "FileId" IN (SELECT "Id" FROM deleted_files)
                                                                                      AND "DeletedAt" IS NULL
                                                                                    RETURNING "Id"
                                                                                )
                                                                                SELECT
                                                                                    (SELECT COUNT(*) FROM deleted_directories) +
                                                                                    (SELECT COUNT(*) FROM deleted_files) +
                                                                                    (SELECT COUNT(*) FROM deleted_versions)
                                                                                """, ct);

        return rowsAffected;
    }

    public async Task<List<BulkDownloadEntry>> GetBulkDownloadEntriesAsync(
        Guid[] directoryIds,
        Guid[] fileIds,
        Guid userId,
        CancellationToken ct = default)
    {
        // ANY(ARRAY[]::uuid[]) = FALSE in Postgres — no conditional branching needed
        return await context.Database.SqlQuery<BulkDownloadEntry>($"""
                                                                   WITH RECURSIVE dir_tree AS (
                                                                       SELECT
                                                                           d."Id",
                                                                           d."Name",
                                                                           d."ParentId",
                                                                           d."Name"::text AS "RelativePath"
                                                                       FROM "Directories" d
                                                                       WHERE  d."Id"      = ANY({directoryIds})
                                                                         AND  d."OwnerId"   = {userId}
                                                                         AND  d."DeletedAt" IS NULL
                                                                       UNION ALL
                                                                       SELECT
                                                                           d."Id",
                                                                           d."Name",
                                                                           d."ParentId",
                                                                           dt."RelativePath" || '/' || d."Name"
                                                                       FROM "Directories" d
                                                                       JOIN dir_tree dt ON d."ParentId" = dt."Id"
                                                                       WHERE d."DeletedAt" IS NULL
                                                                   ),
                                                                   dir_files AS (
                                                                       SELECT
                                                                           f."Id"            AS "FileId",
                                                                           f."Name"          AS "FileName",
                                                                           dt."RelativePath" AS "DirectoryPath"
                                                                       FROM "Files" f
                                                                       JOIN dir_tree dt ON f."DirectoryId" = dt."Id"
                                                                       WHERE f."DeletedAt" IS NULL
                                                                         AND f."OwnerId"   = {userId}
                                                                   ),
                                                                   loose_files AS (
                                                                       SELECT
                                                                           f."Id"   AS "FileId",
                                                                           f."Name" AS "FileName",
                                                                           ''::text AS "DirectoryPath"
                                                                       FROM "Files" f
                                                                       WHERE f."Id"      = ANY({fileIds})
                                                                         AND f."OwnerId"   = {userId}
                                                                         AND f."DeletedAt" IS NULL
                                                                   ),
                                                                   all_files AS (
                                                                       SELECT * FROM dir_files
                                                                       UNION
                                                                       SELECT * FROM loose_files
                                                                   )
                                                                   SELECT
                                                                       af."FileId",
                                                                       af."FileName",
                                                                       af."DirectoryPath",
                                                                       co."StorageKey",
                                                                       co."IsPromoted",
                                                                       u."TempObjectKey",
                                                                       fv."IsEncrypted",
                                                                       fv."EncryptionIv",
                                                                       fv."EncryptionSalt",
                                                                       fv."IntegrityTag",
                                                                       fv."EncryptionHint",
                                                                       fv."IterationCount"
                                                                   FROM all_files af
                                                                   JOIN "Files"          f  ON f."Id"  = af."FileId"
                                                                   JOIN "FileVersions"   fv ON fv."Id" = f."CurrentVersionId"
                                                                   JOIN "ContentObjects" co ON co."Id" = fv."ContentObjectId"
                                                                   LEFT JOIN "Uploads"   u
                                                                          ON u."Hash"        = fv."ContentHash"
                                                                          AND u."Status" = 'Finished'
                                                                          AND co."IsPromoted" = FALSE
                                                                   """)
            .ToListAsync(ct);
    }
}