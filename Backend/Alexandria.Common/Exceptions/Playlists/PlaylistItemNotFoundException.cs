namespace Alexandria.Common.Exceptions.Playlists;

public sealed class PlaylistItemNotFoundException(Guid id)
    : NotFoundException($"Playlist item with id {id} was not found.");