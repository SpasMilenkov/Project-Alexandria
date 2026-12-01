namespace Alexandria.Common.Exceptions;

/// <summary>A value in the request is malformed or out of range.</summary>
public abstract class InvalidInputException(string message, string? field = null, Exception? innerException = null)
    : DomainException(message, field, innerException);