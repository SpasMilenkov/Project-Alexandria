namespace Alexandria.Common.Exceptions.Streaming;

/// <summary>The player tells this conflict apart from a reused request id by its field.</summary>
public sealed class ShuffleAnchorConflictException(string? message = null)
    : ConflictException(message ?? "The requested anchor is not part of the eligible shuffle source.", "AnchorFileId");