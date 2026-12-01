namespace Alexandria.Common.Exceptions;

/// <summary>
/// The record doesn't exist, is in the trash, or belongs to someone else. All three look the same
/// to the caller, so a request can't tell whether another user's record exists.
/// </summary>
public abstract class NotFoundException(string message, string? field = null, Exception? innerException = null)
    : DomainException(message, field, innerException);