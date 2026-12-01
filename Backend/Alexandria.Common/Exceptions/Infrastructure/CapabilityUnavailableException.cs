namespace Alexandria.Common.Exceptions.Infrastructure;

/// <summary>
/// A feature is switched off for this installation. It is a conflict rather than an outage:
/// retrying won't help, and the caller should see why.
/// </summary>
public sealed class CapabilityUnavailableException(string capability)
    : ConflictException($"{capability} is disabled for this installation.");