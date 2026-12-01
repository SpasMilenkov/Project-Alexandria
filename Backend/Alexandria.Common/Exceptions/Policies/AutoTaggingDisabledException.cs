namespace Alexandria.Common.Exceptions.Policies;

/// <summary>
/// The frontend recognises this case by the word "disabled" in the message, so keep it there.
/// </summary>
public sealed class AutoTaggingDisabledException()
    : ConflictException("Auto-tagging is disabled.");