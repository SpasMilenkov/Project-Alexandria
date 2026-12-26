using Alexandria.Data.Models;
using Alexandria.Dto.Autotag;
using Alexandria.Dto.Links;
using Alexandria.Dto.Tags;

namespace Alexandria.Common.Repositories;

public interface ITagRepository : IRepository<Tag>
{
    Task<Tag> CreateAsync(Tag tag, CancellationToken ct = default);

    Task<Tag> UpdateAsync(Tag tag, CancellationToken ct = default);

    // Tag-specific methods
    Task<Tag?> GetByIdAndUserIdAsync(Guid userId, Guid tagId, CancellationToken ct = default);
    Task<Tag?> GetByNameAndUserIdAsync(string name, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Link targets for the live tags among <paramref name="tagIds"/> that <paramref name="userId"/>
    /// can use: their own and the system vocabulary.
    /// </summary>
    Task<IReadOnlyList<LinkTargetDto>> GetLinkTargetsAsync(IReadOnlyCollection<Guid> tagIds, Guid userId,
        CancellationToken ct = default);

    Task<(IEnumerable<TagDto> Tags, int TotalCount)> FindTagsAsync(TagSearchQuery query,
        CancellationToken ct = default);

    /// <summary>The seeded genres and subgenres, untracked.</summary>
    Task<IReadOnlyList<Tag>> GetGenreTaxonomyAsync(CancellationToken ct = default);

    /// <summary>
    /// When the seeded genres last changed, or null while there are none. The API seeds them at
    /// startup, so a worker that started earlier can tell that it used the old ones.
    /// </summary>
    Task<DateTime?> GetGenreTaxonomyChangedAtAsync(CancellationToken ct = default);

    /// <summary>
    /// The name of the genre each of the model's <paramref name="labels"/> is filed under, by label.
    /// It can differ from the genre named in the label. Unknown labels are left out.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> GetGenreParentNamesAsync(IReadOnlyCollection<string> labels,
        CancellationToken ct = default);

    /// <summary>
    /// Live files whose analysis genre tags no longer fit the taxonomy, because a subgenre moved to
    /// another parent: a top-level genre without one of its subgenres, a subgenre without its
    /// parent, or a subgenre that only repeats its parent's name. A tag the user removed still
    /// counts as present, and a subgenre stays when the user removed the parent it repeats.
    /// Syncing the file's stored analysis again corrects them.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetFilesWithOutdatedGenreTagsAsync(CancellationToken ct = default);

    /// <summary>The distinct genre texts stored for live files, per file type.</summary>
    Task<IReadOnlyList<EmbeddedGenre>> GetEmbeddedGenresAsync(CancellationToken ct = default);

    /// <summary>
    /// Makes <paramref name="tagIds"/> the file's genre tags from its own metadata. They take over
    /// tags from audio analysis but keep the confidence, so a tag the file no longer names can go
    /// back to being an analysis tag. Tags the user added or removed keep their row as it is.
    /// </summary>
    Task ReplaceEmbeddedGenreTagsAsync(Guid fileId, IReadOnlyCollection<Guid> tagIds,
        CancellationToken ct = default);

    /// <summary>
    /// Does the same as <see cref="ReplaceEmbeddedGenreTagsAsync"/> for every live file whose genre
    /// text and type are in <paramref name="genres"/>, with <paramref name="matches"/> as the tags
    /// those should have. Returns how many tags changed.
    /// </summary>
    Task<int> ReconcileEmbeddedGenreTagsAsync(IReadOnlyCollection<EmbeddedGenre> genres,
        IReadOnlyCollection<EmbeddedGenreMatch> matches, CancellationToken ct = default);
}