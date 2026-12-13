using Alexandria.Common.Backups;

namespace Alexandria.Common.Services;

/// <summary>
/// Reads the database's own archiving statistics. Any role may read them, so the API's user needs
/// no extra grant.
/// </summary>
public interface IDatabaseArchivingProbe
{
    Task<DatabaseArchiving> ReadAsync(CancellationToken ct);
}
