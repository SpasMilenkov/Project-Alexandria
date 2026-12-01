namespace Alexandria.Common.Exceptions;

/// <summary>Something the request needs is down or not set up on this server.</summary>
public abstract class UnavailableException(string message, string? field = null, Exception? innerException = null)
    : DomainException(message, field, innerException);