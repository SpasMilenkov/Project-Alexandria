using System.Diagnostics.CodeAnalysis;
using Alexandria.Dto.Files;
using Microsoft.Extensions.Caching.Memory;

namespace Alexandria.Services.Preview;

/// <summary>
/// Archive listings and text previews are built by the API when a preview opens. A version's
/// content never changes, so one result serves every later open. The file name is part of the
/// key because it picks the text language and titles the archive listing.
/// </summary>
/// <remarks>
/// Kept apart from the shared memory cache, which counts entries rather than bytes: a text
/// preview can hold a megabyte or more and would push out the small entries stored there.
/// </remarks>
public sealed class InlinePreviewCache : IDisposable
{
    private const long SizeLimitBytes = 32 * 1024 * 1024;

    private static readonly TimeSpan IdleLifetime = TimeSpan.FromMinutes(30);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = SizeLimitBytes });

    public bool TryGet(Guid versionId, string fileName, [NotNullWhen(true)] out PreviewResultDto? preview)
        => _cache.TryGetValue(Key(versionId, fileName), out preview) && preview is not null;

    public void Set(Guid versionId, string fileName, PreviewResultDto preview)
    {
        _cache.Set(Key(versionId, fileName), preview, new MemoryCacheEntryOptions
        {
            Size = EstimateBytes(preview),
            SlidingExpiration = IdleLifetime
        });
    }

    public void Dispose() => _cache.Dispose();

    private static string Key(Guid versionId, string fileName) => $"{versionId}:{fileName}";

    // A rough count of the managed memory a result holds: UTF-16 text plus the per-line and
    // per-token objects of a text preview.
    internal static long EstimateBytes(PreviewResultDto preview)
    {
        var bytes = 256L;

        if (preview.ArchivePreview is not null)
            bytes += preview.ArchivePreview.Length * 2L;

        if (preview.TextPreview is { } text)
            bytes += text.BytesShown * 2 + text.LineCount * 64L + text.TokenCount * 48L;

        return bytes;
    }
}
