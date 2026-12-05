using Alexandria.Data.Models.Enumerators.Monitoring;

namespace Alexandria.Dto.Events.Operational;

/// <summary>
/// The lifetime and severity of one incident on a service; <see cref="End"/> is null while it is
/// still open.
/// </summary>
public sealed record ServiceStatusInterval(
    ServiceType ServiceType,
    OperationalEventSeverity Severity,
    DateTime Start,
    DateTime? End);
