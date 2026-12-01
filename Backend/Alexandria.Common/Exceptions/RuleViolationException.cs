namespace Alexandria.Common.Exceptions;

/// <summary>The request is well formed but breaks a business rule, so retrying it unchanged won't help.</summary>
public abstract class RuleViolationException(string message, string? field = null, Exception? innerException = null)
    : DomainException(message, field, innerException);