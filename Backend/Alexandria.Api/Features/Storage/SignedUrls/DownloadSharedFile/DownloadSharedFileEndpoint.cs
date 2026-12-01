using Alexandria.Common.Services;
using Alexandria.Dto.SignedUrls;
using FastEndpoints;

namespace Alexandria.Api.Features.Storage.SignedUrls.DownloadSharedFile;

internal sealed class DownloadSharedFileRequest
{
    public string Token { get; init; } = string.Empty;
}

/// <summary>
/// The share page reads the status: 429 means the download limit is used up, and any other
/// failure, an expired link included, shows as not found.
/// </summary>
internal sealed class DownloadSharedFileEndpoint(ISignedUrlService signedUrlService)
    : Endpoint<DownloadSharedFileRequest, ShareDownloadResponse>
{
    public override void Configure()
    {
        Get("/share/{Token}/download");
        AllowAnonymous();
    }

    public override async Task HandleAsync(DownloadSharedFileRequest req, CancellationToken ct)
    {
        var result = await signedUrlService.GetDownloadUrlAsync(req.Token, ct);
        await Send.OkAsync(result, ct);
    }
}