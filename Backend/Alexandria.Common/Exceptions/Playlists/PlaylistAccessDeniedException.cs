namespace Alexandria.Common.Exceptions.Playlists;

/// <summary>
/// The playlist belongs to someone else. It surfaces as not found, so a caller can't probe for
/// other users' playlists.
/// </summary>
public sealed class PlaylistAccessDeniedException(Guid playlistId, Guid userId)
    : NotFoundException($"User {userId} does not have access to playlist {playlistId}.");