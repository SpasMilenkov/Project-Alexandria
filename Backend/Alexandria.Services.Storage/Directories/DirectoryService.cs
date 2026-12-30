using Alexandria.Common;
using Alexandria.Common.Exceptions.Directories;
using Alexandria.Common.Services;
using Alexandria.Common.Validation;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Directories;
using Alexandria.Dto.Files;
using Alexandria.Dto.Moves;
using Alexandria.Dto.Trash;
using Alexandria.Services.Storage.Directories.TreeBuilder;
using Alexandria.Services.Storage.Directories.TreeBuilder.Extensions;

namespace Alexandria.Services.Storage.Directories;

using Directory = Data.Models.Directory;
using DirectoryNotFoundException = Common.Exceptions.Directories.DirectoryNotFoundException;

public class DirectoryService(IUnitOfWork unitOfWork, IPolicyBackfillQueue backfillQueue) : IDirectoryService
{
    public Task<bool> SetDirectoryFavoriteAsync(Guid directoryId, Guid userId, bool isStarred,
        CancellationToken ct = default)
    {
        return unitOfWork.Directories.SetDirectoryFavoriteAsync(directoryId, userId, isStarred, ct);
    }

    /// <inheritdoc/>
    public async Task<DirectorySummaryDto> CreateDirectoryAsync(string name, Guid ownerId, Guid? parentId = null,
        CancellationToken ct = default)
    {
        ValidateDirectoryName(name);

        // Check if directory with same name exists in same location
        var nameTaken = await unitOfWork.Directories.ExistsAsync(
            d => d.Name == name && d.ParentId == parentId && d.OwnerId == ownerId && d.DeletedAt == null, ct);

        if (nameTaken)
        {
            throw new DirectoryAlreadyExistsException(name, parentId);
        }

        // Verify parent directory exists and user has access
        if (parentId.HasValue)
        {
            var parentDirectory = await unitOfWork.Directories.GetByIdAsync(parentId.Value, ct) ??
                                  throw new DirectoryNotFoundException(parentId.Value);

            if (parentDirectory.OwnerId != ownerId)
            {
                throw new UnauthorizedDirectoryAccessException(parentId.Value, ownerId);
            }
        }

        var directory = new Directory
        {
            Id = Guid.NewGuid(),
            Name = name,
            OwnerId = ownerId,
            ParentId = parentId,
            CreatedAt = DateTime.UtcNow
        };

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            await unitOfWork.Directories.AddAsync(directory, ct);
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitAsync(ct);

            // A folder that was just created holds nothing yet.
            return directory.ToSummaryDto(treeSize: 0);
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Dictionary<string, Guid?>> CreateDirectorySubTreeAsync(List<string> paths, Guid? parentId,
        Guid userId, CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // Two uploads of the same folder at once would otherwise both try to create it.
            await unitOfWork.Locks.LockTreeAsync(userId, ct);

            if (parentId is { } id && !await DirectoryExistsWithOwnershipAsync(id, userId, ct))
                throw new DirectoryNotFoundException(id);

            var tree = DirectoryTreeBuilder.BuildDirectoryTree(paths, "root", parentId, isRoot: parentId is null);
            var missing = await FindMissingFoldersAsync(tree, userId, ct);

            await unitOfWork.Directories.AddRangeAsync(missing.Select(n => n.ToDirectory(userId)), ct);
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitAsync(ct);

            return DirectoryTreeBuilder.BuildFileToParentMapping(paths, tree);
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    // Goes down one level at a time and points each node at the live folder that already has its
    // name there. A folder that isn't there has nothing below it to look for either.
    private async Task<List<DirectoryNode>> FindMissingFoldersAsync(DirectoryNode root, Guid userId,
        CancellationToken ct)
    {
        var missing = new List<DirectoryNode>();
        List<DirectoryNode> found = [root];

        while (true)
        {
            var children = found.SelectMany(node => node.Children.Values).ToList();

            if (children.Count == 0) return missing;

            var parentIds = found.Select(node => node.Id).ToList();
            var names = children.Select(node => node.Name).Distinct().ToList();

            var existing = (await unitOfWork.Directories.FindAsync(
                    d => parentIds.Contains(d.ParentId) && names.Contains(d.Name) &&
                         d.OwnerId == userId && d.DeletedAt == null, ct))
                .ToDictionary(d => (d.ParentId, d.Name), d => d.Id);

            found = [];

            foreach (var child in children)
            {
                if (existing.TryGetValue((child.ParentId, child.Name), out var id))
                {
                    child.UseExisting(id);
                    found.Add(child);
                }
                else
                {
                    missing.AddRange(DirectoryTreeBuilder.GetAllDirectories(child));
                }
            }
        }
    }

    /// <inheritdoc/>
    public async Task<Directory> GetDirectoryByIdAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var directory = await unitOfWork.Directories.GetByIdAsync(id, ct) ??
                        throw new DirectoryNotFoundException(id);

        return directory.OwnerId != userId ? throw new UnauthorizedDirectoryAccessException(id, userId) : directory;
    }

    /// <inheritdoc/>
    public async Task<DirectorySummaryDto> GetDirectoryDtoByIdAsync(Guid id, Guid userId,
        CancellationToken ct = default)
    {
        return await unitOfWork.Directories.GetDirectorySummaryAsync(id, userId, ct) ??
               throw new DirectoryNotFoundException(id);
    }

    /// <inheritdoc/>
    public Task<PaginatedResult<DirectorySummaryDto>> FindDirectoryAsync(Guid userId, DirectorySearchQuery query,
        CancellationToken ct = default)
    {
        return unitOfWork.Directories.FindDirectoryAsync(userId, query, ct);
    }

    /// <inheritdoc/>
    public async Task<PaginatedResult<DirectorySummaryDto>> GetPaginatedDirectoriesAsync(Guid id, Guid userId,
        int currentPage = 1,
        int pageSize = 25,
        SortDirection sortDirection = SortDirection.Asc,
        SortBy sortBy = SortBy.Name,
        CancellationToken ct = default)
    {
        return await unitOfWork.Directories.GetSubdirectoriesAsync(id, userId, currentPage, pageSize, sortDirection,
            sortBy, ct);
    }

    /// <inheritdoc/>
    public async Task<PaginatedResult<DirectorySummaryDto>> GetRootDirectoriesAsync(Guid ownerId, int page = 1,
        int pageSize = 25,
        SortDirection sortDirection = SortDirection.Asc,
        SortBy sortBy = SortBy.Name, CancellationToken ct = default)
    {
        return await unitOfWork.Directories.GetRootDirectoriesAsync(ownerId, page, pageSize, sortBy, sortDirection,
            ct);
    }

    /// <inheritdoc/>
    public async Task<List<PathPartDto>> GetDirectoryPathAsync(Guid directoryId, Guid userId,
        CancellationToken ct = default)
    {
        await VerifyDirectoryAccessAsync(directoryId, userId, ct);

        return await unitOfWork.Directories.GetDirectoryPathAsync(directoryId, ct);
    }

    /// <inheritdoc/>
    public async Task<DirectoryDto> UpdateDirectoryAsync(Guid id, string name, Guid userId,
        CancellationToken ct = default)
    {
        ValidateDirectoryName(name);

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            // Taken before the folder is read, because saving writes its whole row: a move or delete
            // that finished in between would be undone.
            await unitOfWork.Locks.LockTreeAsync(userId, ct);

            var directory = await GetDirectoryByIdAsync(id, userId, ct);

            if (directory.SystemKind is { } kind)
                throw new SystemDirectoryProtectedException(directory.Id, kind, "renamed");

            await unitOfWork.Locks.LockDirectoryNamesAsync(directory.ParentId, userId, ct);

            // Check if another directory with same name exists in same location
            var nameTaken = await unitOfWork.Directories.ExistsAsync(
                d => d.Name == name && d.ParentId == directory.ParentId &&
                     d.OwnerId == userId && d.Id != id && d.DeletedAt == null, ct);

            if (nameTaken)
            {
                throw new DirectoryAlreadyExistsException(name, directory.ParentId);
            }

            directory.Name = name;
            directory.UpdatedAt = DateTime.UtcNow;
            directory.UpdatedBy = userId;

            unitOfWork.Directories.Update(directory);
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitAsync(ct);

            var childIds = directory.Children?.Select(c => c.Id).ToList() ?? [];
            var childTreeSizes = await unitOfWork.Directories.GetTreeSizesAsync(childIds, ct);

            return directory.ToDto(childTreeSizes);
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RenamedItemDto>> MoveDirectoryAsync(Guid[] ids, Guid? newParentId, Guid userId,
        IReadOnlyDictionary<Guid, string>? names = null, CancellationToken ct = default)
    {
        if (ids.Length == 0) return [];

        // An undo sends the names of its files along, which follow other rules.
        foreach (var (_, name) in names?.Where(n => ids.Contains(n.Key)) ?? [])
            ValidateDirectoryName(name);

        var systemDirectory = await unitOfWork.Directories.FirstOrDefaultAsync(
            d => ids.Contains(d.Id) && d.OwnerId == userId && d.SystemKind != null, ct);

        if (systemDirectory?.SystemKind is { } kind)
            throw new SystemDirectoryProtectedException(systemDirectory.Id, kind, "moved");

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            // Taken before anything is read, so the destination can't be deleted while folders move
            // into it, and two folders can't be moved into each other.
            await unitOfWork.Locks.LockTreeAsync(userId, ct);

            // Read before the move: a folder only needs a sweep when the policy it inherits changes
            IReadOnlyDictionary<Guid, Guid?> inheritedBefore = new Dictionary<Guid, Guid?>();
            if (newParentId is not null)
                inheritedBefore = await GetInheritedPolicyIdsAsync(ids, userId, ct);

            var moved = await unitOfWork.Directories.MoveDirectoriesAsync(ids, newParentId, userId, names, ct);
            await unitOfWork.SaveChangesAsync(ct);

            if (newParentId is not null)
                await EnqueueMovedInBackfillAsync(moved.Ids, inheritedBefore, ct);

            await unitOfWork.CommitAsync(ct);

            return moved.Renamed;
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <summary>
    /// The nearest inherited policy above each folder the user may move. The others are left out
    /// here, and make the move itself fail.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, Guid?>> GetInheritedPolicyIdsAsync(Guid[] requestedIds,
        Guid userId, CancellationToken ct)
    {
        var movable = await unitOfWork.Directories.FindAsync(d => requestedIds.Contains(d.Id)
                                                                  && d.OwnerId == userId && d.DeletedAt == null, ct);

        var inherited = new Dictionary<Guid, Guid?>();

        // Folders that share a parent inherit the same policy, so each parent is looked up once
        foreach (var siblings in movable.GroupBy(d => d.ParentId))
        {
            var policy = await unitOfWork.DirectoryPolicies.ResolveInheritedPolicyAboveAsync(siblings.First().Id, ct);

            foreach (var directory in siblings)
                inherited[directory.Id] = policy?.Id;
        }

        return inherited;
    }

    /// <summary>
    /// A moved folder brings its own policy along, so only the parts of its tree that inherit
    /// from above can follow a different policy: the nearest inherited one at the destination.
    /// Folders that inherited that same policy before, or whose own inherited policy governs their
    /// whole tree, have nothing new to get. The rest are sent as roots; the sweep expands their
    /// trees and leaves out every folder another policy governs. All moved folders share one
    /// parent, so one lookup finds that policy for all of them.
    /// </summary>
    private async Task EnqueueMovedInBackfillAsync(IReadOnlyList<Guid> movedIds,
        IReadOnlyDictionary<Guid, Guid?> inheritedBefore, CancellationToken ct)
    {
        if (movedIds.Count == 0) return;

        var policy = await unitOfWork.DirectoryPolicies.ResolveInheritedPolicyAboveAsync(movedIds[0], ct);
        if (policy is null) return;

        var changed = movedIds.Where(id => inheritedBefore.GetValueOrDefault(id) != policy.Id).ToList();
        if (changed.Count == 0) return;

        var ownPolicies = await unitOfWork.DirectoryPolicies.GetWithRulesByDirectoryIdsAsync(changed, ct);
        var selfGoverned = ownPolicies
            .Where(p => p.InheritedByChildren && p.Rules.Any(r => r.DeletedAt == null))
            .Select(p => p.DirectoryId)
            .ToHashSet();

        var roots = changed.Where(id => !selfGoverned.Contains(id)).ToList();
        if (roots.Count == 0) return;

        await backfillQueue.EnqueuePolicyAsync(policy, DateTimeOffset.UtcNow, limitToSubtreesOf: roots, ct: ct);
    }

    /// <inheritdoc/>
    public async Task DeleteDirectoryAsync(Guid id, Guid userId, bool force = false, CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // Otherwise a file restored into the folder at the same moment would be missed, and end
            // up live inside a deleted folder.
            await unitOfWork.Locks.LockTreeAsync(userId, ct);
            await MoveToTrashAsync(id, userId, force, ct);
            await unitOfWork.CommitAsync(ct);
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    private async Task MoveToTrashAsync(Guid id, Guid userId, bool force, CancellationToken ct)
    {
        var directory = await GetDirectoryByIdAsync(id, userId, ct);

        if (directory.SystemKind is { } kind)
            throw new SystemDirectoryProtectedException(directory.Id, kind, "deleted");

        if (!force)
        {
            var childCount = await unitOfWork.Directories.CountAsync(
                d => d.ParentId == id && d.DeletedAt == null, ct);

            var fileCount = await unitOfWork.Files.CountAsync(
                f => f.DirectoryId == id && f.DeletedAt == null, ct);

            if (childCount + fileCount > 0)
            {
                throw new DirectoryNotEmptyException(id, childCount + fileCount);
            }

            // empty directory, no recursion needed
            unitOfWork.Directories.Remove(directory);
            await unitOfWork.SaveChangesAsync(ct);
            return;
        }

        var affected = await unitOfWork.Directories.DeleteDirectoryTreeAsync(id, userId, ct);
        if (affected == 0)
            throw new DirectoryNotFoundException(id);
    }

    /// <inheritdoc/>
    public async Task<bool> DirectoryExistsWithOwnershipAsync(Guid id, Guid ownerId, CancellationToken ct = default)
    {
        return await unitOfWork.Directories.ExistsAsync(d => d.Id == id && d.DeletedAt == null && d.OwnerId == ownerId,
            ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RenamedItemDto>> CopyDirectoryAsync(Guid directoryId, Guid? destinationId,
        Guid userId, CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // Taken before the destination is checked, so it can't be deleted while a folder is copied into it.
            await unitOfWork.Locks.LockTreeSharedAsync(userId, ct);

            if (destinationId is { } destination && !await DirectoryExistsWithOwnershipAsync(destination, userId, ct))
                throw new DirectoryNotFoundException(destination);

            var copied = await unitOfWork.Directories.CopyDirectoryAsync(directoryId, destinationId, userId, ct);

            if (destinationId is { } target)
                await EnqueueCopiedInBackfillAsync(target, copied.DirectoryId, ct);

            await unitOfWork.CommitAsync(ct);

            return copied.Renamed;
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <summary>
    /// Brings the copied tree up to the destination's rules. Copied folders carry no policies, so
    /// the whole tree follows the destination's, and it holds only copies, so a sweep of that
    /// tree reaches exactly them without listing every file in the message. The copies arrive
    /// with their source's tags, enrichment and finished transcode, so the sweep only adds what
    /// the rules ask for beyond that, such as a missing rung.
    /// </summary>
    private async Task EnqueueCopiedInBackfillAsync(Guid destinationId, Guid copiedDirectoryId, CancellationToken ct)
    {
        var policy = await unitOfWork.DirectoryPolicies.ResolveEffectivePolicyAsync(destinationId, ct);
        if (policy is null) return;

        await backfillQueue.EnqueuePolicyAsync(policy, DateTimeOffset.UtcNow,
            limitToSubtreesOf: [copiedDirectoryId], ct: ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RestoredItemDto>> RestoreFromTrashAsync(TrashSelection selection, Guid userId,
        CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            var restored = await unitOfWork.Directories.RestoreFromTrashAsync(selection, userId, ct);

            // Share links and transcodes refuse content that is still marked for the cleanup.
            await unitOfWork.ContentObjects.ClearOrphaned(DateTime.UtcNow, ct);
            await unitOfWork.CommitAsync(ct);

            return restored;
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<PaginatedResult<TrashItemDto>> GetTrashAsync(Guid userId, TrashQuery query,
        CancellationToken ct = default)
    {
        return await unitOfWork.Directories.GetTrashAsync(userId, query, ct);
    }

    /// <inheritdoc/>
    public async Task<PaginatedResult<TrashItemDto>> GetTrashContentsAsync(Guid directoryId, Guid userId, int page,
        int pageSize, CancellationToken ct = default)
    {
        return await unitOfWork.Directories.GetTrashContentsAsync(directoryId, userId, page, pageSize, ct)
               ?? throw new DirectoryNotFoundException(directoryId);
    }

    // Private helper methods
    private async Task VerifyDirectoryAccessAsync(Guid directoryId, Guid userId, CancellationToken ct)
    {
        var directory = await unitOfWork.Directories.GetByIdAsync(directoryId, ct) ??
                        throw new DirectoryNotFoundException(directoryId);

        if (directory.OwnerId != userId)
        {
            throw new UnauthorizedDirectoryAccessException(directoryId, userId);
        }
    }

    private static void ValidateDirectoryName(string name)
    {
        var problem = DirectoryNameRules.FindProblem(name);

        if (problem is not null)
        {
            throw new InvalidDirectoryNameException(name, problem);
        }
    }
}