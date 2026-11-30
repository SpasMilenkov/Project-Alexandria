using Alexandria.Data.Models;
using Alexandria.Dto.Directories;
using Directory = Alexandria.Data.Models.Directory;

namespace Alexandria.Common.Policies;

/// <summary>Which folders a policy governs, under the same nearest-policy-wins rule uploads use.</summary>
public static class PolicyScope
{
    /// <summary>
    /// The folders a sweep of this policy's rules covers, so a backfill reaches the same files an
    /// upload under this policy would.
    /// </summary>
    public static async Task<IReadOnlyList<Guid>> ResolveGovernedDirectoryIdsAsync(
        IUnitOfWork unitOfWork, DirectoryPolicy policy, CancellationToken ct = default)
    {
        if (!policy.InheritedByChildren) return [policy.DirectoryId];

        var subdirectories = (await unitOfWork.Directories.GetAllSubDirectoriesAsync(policy.DirectoryId, ct)).ToList();
        var subdirectoryIds = subdirectories.Select(d => d.Id).ToList();

        var subdirectoryPolicies = await unitOfWork.DirectoryPolicies
            .GetWithRulesByDirectoryIdsAsync(subdirectoryIds, ct);

        return GovernedDirectoryIds(policy.DirectoryId, subdirectories, subdirectoryPolicies);
    }

    /// <summary>
    /// The governed folders a sweep covers: only those inside the trees of
    /// <paramref name="limitToSubtreesOf"/> and holding one of <paramref name="limitToFileIds"/>
    /// when given. A limit never adds a folder, so one another policy governs stays out even
    /// inside a tree that was asked for. A limited sweep reads only what its limit reaches, never
    /// the policy's whole tree.
    /// </summary>
    public static async Task<IReadOnlyList<Guid>> ResolveSweptDirectoryIdsAsync(
        IUnitOfWork unitOfWork, DirectoryPolicy policy, IReadOnlyList<Guid>? limitToSubtreesOf,
        IReadOnlyList<Guid>? limitToFileIds, CancellationToken ct = default)
    {
        if (limitToFileIds is not null)
            return await ResolveFoldersOfFilesAsync(unitOfWork, policy, limitToFileIds, limitToSubtreesOf, ct);

        if (limitToSubtreesOf is not null)
            return await ResolveGovernedInSubtreesAsync(unitOfWork, policy, limitToSubtreesOf, ct);

        return await ResolveGovernedDirectoryIdsAsync(unitOfWork, policy, ct);
    }

    /// <summary>The governed folders that are also in <paramref name="limitToDirectoryIds"/>, or all of them.</summary>
    public static IReadOnlyList<Guid> LimitTo(IReadOnlyList<Guid> governed, IReadOnlyList<Guid>? limitToDirectoryIds)
    {
        if (limitToDirectoryIds is null) return governed;

        var allowed = limitToDirectoryIds.ToHashSet();

        return governed.Where(allowed.Contains).ToList();
    }

    /// <summary>
    /// For a policy its children inherit: its own folder plus every descendant whose effective
    /// policy is this one. A descendant with its own policy is governed by that policy instead,
    /// and so is its whole subtree when that policy is inherited too. A descendant policy without
    /// live rules governs nothing, so it leaves its folder with us, as uploads do.
    /// </summary>
    /// <param name="subdirectoryPolicies">Descendant policies with their live rules loaded.</param>
    public static IReadOnlyList<Guid> GovernedDirectoryIds(
        Guid rootDirectoryId,
        IEnumerable<Directory> subdirectories,
        IEnumerable<DirectoryPolicy> subdirectoryPolicies)
    {
        var childrenByParent = subdirectories.ToLookup(d => d.ParentId, d => d.Id);

        var governed = new List<Guid> { rootDirectoryId };
        CollectGoverned(childrenByParent[rootDirectoryId], childrenByParent,
            OwnPolicyIsInherited(subdirectoryPolicies), governed);

        return governed;
    }

    /// <summary>
    /// The folders the files sit in now, each kept only when this policy is the one an upload
    /// there would follow. Moved files usually share one folder, so this costs a lookup or two.
    /// </summary>
    private static async Task<IReadOnlyList<Guid>> ResolveFoldersOfFilesAsync(
        IUnitOfWork unitOfWork, DirectoryPolicy policy, IReadOnlyList<Guid> fileIds,
        IReadOnlyList<Guid>? limitToSubtreesOf, CancellationToken ct)
    {
        var files = await unitOfWork.Files.FindAsync(f => fileIds.Contains(f.Id) && f.DirectoryId != null, ct);
        IReadOnlyList<Guid> folderIds = files.Select(f => f.DirectoryId!.Value).Distinct().ToList();

        if (limitToSubtreesOf is not null)
        {
            var tree = await unitOfWork.Directories.GetSubtreeAsync(limitToSubtreesOf, ct);
            folderIds = LimitTo(folderIds, tree.Select(n => n.Id).ToList());
        }

        var governed = new List<Guid>();

        foreach (var folderId in folderIds)
        {
            var effective = await unitOfWork.DirectoryPolicies.ResolveEffectivePolicyAsync(folderId, ct);
            if (effective?.Id == policy.Id) governed.Add(folderId);
        }

        return governed;
    }

    /// <summary>
    /// Walks only the requested trees. Outside its own folder, a policy reaches a tree only through
    /// what the tree's root inherits from above it, so each root's parent is looked up once and the
    /// walk starts from the roots instead of the policy's folder.
    /// </summary>
    private static async Task<IReadOnlyList<Guid>> ResolveGovernedInSubtreesAsync(
        IUnitOfWork unitOfWork, DirectoryPolicy policy, IReadOnlyList<Guid> rootIds, CancellationToken ct)
    {
        var tree = await unitOfWork.Directories.GetSubtreeAsync(rootIds, ct);
        var treeIds = tree.Select(n => n.Id).ToList();

        // A tree holding the policy's own folder can hold all of its scope, so walk it from there
        if (treeIds.Contains(policy.DirectoryId))
            return LimitTo(await ResolveGovernedDirectoryIdsAsync(unitOfWork, policy, ct), treeIds);

        if (!policy.InheritedByChildren) return [];

        var policies = await unitOfWork.DirectoryPolicies.GetWithRulesByDirectoryIdsAsync(treeIds, ct);
        var ownPolicyIsInherited = OwnPolicyIsInherited(policies);
        var childrenByParent = tree.ToLookup(n => n.ParentId, n => n.Id);

        var governed = new List<Guid>();

        foreach (var siblings in TopmostRoots(tree, rootIds).GroupBy(n => n.ParentId))
        {
            if (siblings.Key is null) continue;

            // Folders that share a parent inherit the same policy from above it
            var above = await unitOfWork.DirectoryPolicies.ResolveInheritedPolicyAboveAsync(siblings.First().Id, ct);
            if (above?.Id != policy.Id) continue;

            CollectGoverned(siblings.Select(n => n.Id), childrenByParent, ownPolicyIsInherited, governed);
        }

        return governed;
    }

    /// <summary>A requested root inside another requested tree is reached by that tree's walk.</summary>
    private static IEnumerable<DirectoryTreeNode> TopmostRoots(IReadOnlyList<DirectoryTreeNode> tree,
        IReadOnlyList<Guid> rootIds)
    {
        var requested = rootIds.ToHashSet();
        var inTree = tree.Select(n => n.Id).ToHashSet();

        return tree.Where(n => requested.Contains(n.Id)
                               && (n.ParentId is null || !inTree.Contains(n.ParentId.Value)));
    }

    /// <summary>Whether each folder's own policy with live rules is shared with its children.</summary>
    private static Dictionary<Guid, bool> OwnPolicyIsInherited(IEnumerable<DirectoryPolicy> policies)
        => policies
            .Where(p => p.DeletedAt == null && p.Rules.Any(r => r.DeletedAt == null))
            .GroupBy(p => p.DirectoryId)
            .ToDictionary(g => g.Key, g => g.Any(p => p.InheritedByChildren));

    /// <summary>
    /// Adds <paramref name="starts"/> and their descendants that inherit the policy being walked,
    /// stopping at a folder whose own policy is inherited. Each folder is visited once, so a broken
    /// parent cycle cannot loop the walk.
    /// </summary>
    private static void CollectGoverned(
        IEnumerable<Guid> starts,
        ILookup<Guid?, Guid> childrenByParent,
        IReadOnlyDictionary<Guid, bool> ownPolicyIsInherited,
        List<Guid> governed)
    {
        var visited = governed.ToHashSet();
        var pending = new Stack<Guid>(starts);

        while (pending.Count > 0)
        {
            var directoryId = pending.Pop();
            if (!visited.Add(directoryId)) continue;

            if (ownPolicyIsInherited.TryGetValue(directoryId, out var inherited))
            {
                if (inherited) continue;

                // A policy only for this folder leaves its children to the nearest inherited one,
                // which is the one being walked.
            }
            else
            {
                governed.Add(directoryId);
            }

            foreach (var child in childrenByParent[directoryId])
                pending.Push(child);
        }
    }
}
