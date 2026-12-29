namespace Alexandria.Repositories.Copying;

/// <summary>The names in use in each folder, while several items at once are given theirs.</summary>
internal sealed class TakenNames(StringComparer comparer)
{
    private readonly Dictionary<Guid, HashSet<string>> _byFolder = [];

    public void Add(Guid? folderId, string name) => NamesIn(folderId).Add(name);

    /// <summary>The name itself when it's free, otherwise numbered. Either way it's taken afterwards.</summary>
    public string Claim(Guid? folderId, string name, bool keepExtension)
    {
        var names = NamesIn(folderId);
        var free = CopyNames.FirstFree(name, names, keepExtension);
        names.Add(free);

        return free;
    }

    private HashSet<string> NamesIn(Guid? folderId)
    {
        // Home has no id, and a dictionary can't hold a null key.
        var key = folderId ?? Guid.Empty;

        if (_byFolder.TryGetValue(key, out var names)) return names;

        names = new HashSet<string>(comparer);
        _byFolder[key] = names;

        return names;
    }
}
