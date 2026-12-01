namespace Alexandria.Common.Exceptions.Playlists;

public sealed class PlaylistNotFoundException(Guid id)
    : NotFoundException($"Playlist with id {id} was not found.");