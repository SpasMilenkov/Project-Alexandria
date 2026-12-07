namespace Alexandria.Services.Storage.AutoTagging;

/// <summary>
/// Turns the genre stored in audio files into genre tags. Needs no analysis model, so it only
/// follows the automatic tagging switch.
/// </summary>
public interface IEmbeddedGenreTagService
{
    /// <summary>
    /// Brings a file's embedded genre tags in line with <paramref name="genre"/>. Tags the user
    /// added or removed are left alone, and so are analysis tags the genre doesn't name.
    /// </summary>
    Task SyncFileAsync(Guid fileId, string mimeType, string? genre, CancellationToken ct = default);

    /// <summary>
    /// Does the same for every file already in the library, which also corrects tags after the
    /// genre aliases change. Returns how many tags changed. Safe to repeat.
    /// </summary>
    Task<int> BackfillAsync(CancellationToken ct = default);
}
