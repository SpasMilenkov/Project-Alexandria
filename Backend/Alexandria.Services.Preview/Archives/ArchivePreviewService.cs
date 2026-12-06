using System.Text.Json;
using Alexandria.Common.Services;
using SharpCompress.Archives;

namespace Alexandria.Services.Preview.Archives;

public class ArchivePreviewService : IArchivePreviewService
{
    private const int MaxFiles = 200;

    // Directories are skipped but still read, so they count toward this cap too; otherwise an
    // archive of nothing but directories is read to its end.
    private const int MaxScannedEntries = 1_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public async Task<(string? data, string mimeType)> GenerateArchivePreviewAsync(
        Stream archiveStream,
        string fileName,
        CancellationToken ct = default)
    {
        await using var archive = await ArchiveFactory.OpenAsyncArchive(archiveStream, cancellationToken: ct);

        var entries = new List<object>();
        var scanned = 0;
        var truncated = false;

        await foreach (var entry in archive.EntriesAsync.WithCancellation(ct))
        {
            if (scanned == MaxScannedEntries || entries.Count == MaxFiles)
            {
                truncated = true;
                break;
            }

            scanned++;
            if (entry.IsDirectory)
                continue;

            entries.Add(new
            {
                entry.Key,
                SizeKB = entry.Size / 1024,
                Modified = entry.LastModifiedTime
            });
        }

        var previewData = new
        {
            FileCount = entries.Count,
            FileName = fileName,
            Truncated = truncated,
            Entries = entries
        };

        var json = JsonSerializer.Serialize(previewData, JsonOptions);
        return (json, "application/json");
    }
}
