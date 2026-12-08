namespace Alexandria.Services.Streaming.Playlists;

/// <summary>One file of an album title, before it is known which album of that title it belongs to.</summary>
internal sealed record AlbumTrack(
    Guid FileId,
    Guid? DirectoryId,
    string Album,
    IReadOnlyList<string> Artists);
