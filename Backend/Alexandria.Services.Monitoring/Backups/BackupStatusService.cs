using System.Text.Json;
using System.Text.Json.Serialization;
using Alexandria.Common.Config;
using Alexandria.Common.Services;
using Alexandria.Dto.Backups;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Alexandria.Services.Monitoring.Backups;

public sealed class BackupStatusService(
    IDatabaseArchivingProbe archiving,
    IOptions<BackupStatusConfig> options,
    IHostEnvironment environment,
    TimeProvider time,
    ILogger<BackupStatusService> logger) : IBackupStatusService
{
    // The file's own format, written by the Builder: camelCase names and enums by name.
    private static readonly JsonSerializerOptions FileOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<BackupStatusDto> GetAsync(CancellationToken ct)
    {
        var reading = await ReadAsync(ct);

        return BackupHealthRules.Evaluate(reading, await archiving.ReadAsync(ct), time.GetUtcNow());
    }

    private async Task<BackupStatusReading> ReadAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Value.StatusFile)) return new BackupStatusReading { Configured = false };

        var path = Path.GetFullPath(options.Value.StatusFile, environment.ContentRootPath);

        if (!File.Exists(path)) return new BackupStatusReading { Configured = true };

        try
        {
            await using var stream = File.OpenRead(path);
            var report = await JsonSerializer.DeserializeAsync<BackupStatusReport>(stream, FileOptions, ct);

            if (report?.Version == BackupStatusReport.SupportedVersion) return new BackupStatusReading { Configured = true, Report = report };

            logger.LogWarning("The backup status file {Path} has format version {Version}, and this server reads {Supported}",
                path, report?.Version, BackupStatusReport.SupportedVersion);
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(error, "The backup status file {Path} could not be read", path);
        }

        return new BackupStatusReading { Configured = true, Unreadable = true };
    }
}
