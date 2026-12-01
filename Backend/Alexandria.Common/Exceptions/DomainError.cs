namespace Alexandria.Common.Exceptions;

/// <summary>One message for the caller, tied to a request field or to the request as a whole.</summary>
public sealed record DomainError(string? Field, string Message);