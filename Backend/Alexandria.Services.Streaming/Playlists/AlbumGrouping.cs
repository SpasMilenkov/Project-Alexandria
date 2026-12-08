using Alexandria.Dto.Files.Streaming.Playlist;

namespace Alexandria.Services.Streaming.Playlists;

/// <summary>
/// Decides which tracks form one album. Tracks with the same title belong together when they
/// share a credited artist or an album folder, directly or through other tracks. The lead artist
/// alone is not enough: soundtracks change it from track to track. The title alone is not enough
/// either, or every "Greatest Hits" would be one album.
/// </summary>
internal static class AlbumGrouping
{
    public static IReadOnlyList<AlbumGroup> Group(IEnumerable<AutoPlaylistGroupingRow> rows)
    {
        var tracksByTitle = new Dictionary<string, List<AlbumTrack>>(StringComparer.Ordinal);
        var folderSizes = new Dictionary<Guid, int>();

        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Album))
                continue;

            var artists = ArtistNames.Split(row.Artist);
            if (artists.Count == 0)
                continue;

            var title = row.Album.Trim();
            var titleKey = title.ToLowerInvariant();

            if (!tracksByTitle.TryGetValue(titleKey, out var tracks))
            {
                tracks = [];
                tracksByTitle[titleKey] = tracks;
            }

            tracks.Add(new AlbumTrack(row.FileId, row.DirectoryId, title, artists));

            if (row.DirectoryId is { } folderId)
                folderSizes[folderId] = folderSizes.GetValueOrDefault(folderId) + 1;
        }

        return tracksByTitle
            .SelectMany(title => SplitIntoAlbums(title.Value, folderSizes)
                .Select(tracks => ToGroup(title.Key, tracks)))
            .OrderBy(g => g.ArtistKey, StringComparer.Ordinal)
            .ThenBy(g => g.AlbumKey, StringComparer.Ordinal)
            .ToList();
    }

    private static IEnumerable<List<AlbumTrack>> SplitIntoAlbums(
        List<AlbumTrack> tracks, IReadOnlyDictionary<Guid, int> folderSizes)
    {
        var byArtist = tracks
            .SelectMany(track => track.Artists.Select(artist => (Key: ArtistNames.Key(artist)!, Track: track)))
            .ToLookup(entry => entry.Key, entry => entry.Track, StringComparer.Ordinal);

        var byAlbumFolder = InAlbumFolders(tracks, folderSizes).ToLookup(track => track.DirectoryId);
        var placed = new HashSet<AlbumTrack>(ReferenceEqualityComparer.Instance);

        foreach (var start in tracks)
        {
            if (!placed.Add(start))
                continue;

            var album = new List<AlbumTrack> { start };

            // The list grows while it is walked, so tracks reached through other tracks join too
            for (var index = 0; index < album.Count; index++)
            {
                var track = album[index];
                var related = track.Artists
                    .SelectMany(artist => byArtist[ArtistNames.Key(artist)!])
                    .Concat(byAlbumFolder[track.DirectoryId]);

                album.AddRange(related.Where(placed.Add));
            }

            yield return album;
        }
    }

    // A folder counts as the album's own when most of its tagged tracks have this title, so a few
    // stray files don't matter. In a mixed folder, or the library root, sharing it means nothing.
    private static IEnumerable<AlbumTrack> InAlbumFolders(
        List<AlbumTrack> tracks, IReadOnlyDictionary<Guid, int> folderSizes)
    {
        return tracks
            .GroupBy(track => track.DirectoryId)
            .Where(folder => folder.Key is { } folderId && folder.Count() * 2 > folderSizes[folderId])
            .SelectMany(folder => folder);
    }

    // Named after the artist who leads the most tracks
    private static AlbumGroup ToGroup(string titleKey, List<AlbumTrack> tracks)
    {
        var lead = tracks
            .GroupBy(track => ArtistNames.Key(track.Artists[0])!, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .First();

        var creditedKeys = tracks
            .SelectMany(track => track.Artists)
            .Select(artist => ArtistNames.Key(artist)!)
            .ToHashSet(StringComparer.Ordinal);

        return new AlbumGroup(
            lead.Key,
            titleKey,
            lead.First().Artists[0],
            tracks[0].Album,
            creditedKeys,
            tracks.Select(track => track.FileId).ToList());
    }
}
