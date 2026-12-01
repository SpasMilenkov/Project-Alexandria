namespace Alexandria.Common.Exceptions;

/// <summary>A usage cap is used up, such as the download count of a share link.</summary>
public abstract class LimitReachedException(string message, string? field = null, Exception? innerException = null)
    : DomainException(message, field, innerException);