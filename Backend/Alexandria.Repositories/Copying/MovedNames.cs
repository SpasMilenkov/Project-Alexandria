using Alexandria.Dto.Moves;

namespace Alexandria.Repositories.Copying;

/// <summary>Names for files or folders that are moved or copied into the same folder together.</summary>
internal static class MovedNames
{
    /// <summary>
    /// Gives every item its own name, or the one <paramref name="names"/> asks for, numbered when
    /// it's taken. The names are added to <paramref name="taken"/>, so two of them never end up
    /// with the same one.
    /// </summary>
    public static List<RenamedItemDto> Claim(IEnumerable<(Guid Id, string Name)> items,
        IReadOnlyDictionary<Guid, string>? names, HashSet<string> taken, bool keepExtension)
    {
        var placed = new List<RenamedItemDto>();

        foreach (var (id, currentName) in items)
        {
            var wanted = names?.GetValueOrDefault(id) ?? currentName;
            var name = CopyNames.FirstFree(wanted, taken, keepExtension);

            taken.Add(name);
            placed.Add(new RenamedItemDto { Id = id, OldName = wanted, Name = name });
        }

        return placed;
    }

    public static List<RenamedItemDto> OnlyRenamed(IEnumerable<RenamedItemDto> placed) =>
        placed.Where(item => item.Name != item.OldName).ToList();
}
