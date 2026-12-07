using Alexandria.Common.Config;
using Alexandria.Common.Helpers;
using Alexandria.Common.Repositories;
using Alexandria.Data.Seeders.Tagging;
using Alexandria.Dto.Autotag;
using Microsoft.Extensions.Options;

namespace Alexandria.Services.Storage.AutoTagging;

public class EmbeddedGenreTagService(
    ITagRepository tags,
    IOptions<ProcessingCapabilities> capabilities) : IEmbeddedGenreTagService
{
    public async Task SyncFileAsync(Guid fileId, string mimeType, string? genre, CancellationToken ct = default)
    {
        if (!capabilities.Value.Autotagging || !AutoTagSupportedFileTypes.IsSupported(mimeType)) return;

        IReadOnlyCollection<Guid> tagIds = [];

        if (!string.IsNullOrWhiteSpace(genre))
        {
            var matcher = await CreateMatcherAsync(ct);
            tagIds = matcher.Match(genre);
        }

        await tags.ReplaceEmbeddedGenreTagsAsync(fileId, tagIds, ct);
    }

    public async Task<int> BackfillAsync(CancellationToken ct = default)
    {
        if (!capabilities.Value.Autotagging) return 0;

        var genres = await tags.GetEmbeddedGenresAsync(ct);
        if (genres.Count == 0) return 0;

        var matcher = await CreateMatcherAsync(ct);
        var matches = new List<EmbeddedGenreMatch>();

        foreach (var genre in genres.Where(g => AutoTagSupportedFileTypes.IsSupported(g.MimeType)))
        {
            matches.AddRange(matcher.Match(genre.Genre).Select(tagId => new EmbeddedGenreMatch
            {
                Genre = genre.Genre,
                MimeType = genre.MimeType,
                TagId = tagId,
            }));
        }

        return await tags.ReconcileEmbeddedGenreTagsAsync(genres, matches, ct);
    }

    private async Task<EmbeddedGenreMatcher> CreateMatcherAsync(CancellationToken ct)
    {
        var genreTags = await tags.GetGenreTaxonomyAsync(ct);

        return new EmbeddedGenreMatcher(genreTags, GenreAliases.All);
    }
}
