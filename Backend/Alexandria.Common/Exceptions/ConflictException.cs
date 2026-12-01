namespace Alexandria.Common.Exceptions;

/// <summary>The request clashes with the current state, such as a taken name or a newer version.</summary>
public abstract class ConflictException(string message, string? field = null, Exception? innerException = null)
    : DomainException(message, field, innerException);