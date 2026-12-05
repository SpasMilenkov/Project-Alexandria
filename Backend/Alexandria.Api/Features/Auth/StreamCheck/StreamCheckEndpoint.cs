using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Auth.StreamCheck;

internal sealed class StreamCheckEndpoint(IFileService fileService) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/auth/stream-check");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var uri = HttpContext.Request.Headers["X-Original-URI"].FirstOrDefault();

        if (string.IsNullOrEmpty(uri))
        {
            await Send.UnauthorizedAsync(ct);
            return;
        }

        // uri format: /stream/{versionId}/...
        // nginx serves the normalised path, so a dot segment or an encoded character could make
        // the checked version differ from the one Garage returns.
        var path = uri.Split('?')[0];
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2
            || segments[0] != "stream"
            || path.Contains('%')
            || path.Contains('\\')
            || segments.Any(s => s is "." or "..")
            || !Guid.TryParse(segments[1], out var versionId))
        {
            await Send.UnauthorizedAsync(ct);
            return;
        }

        // A copied file plays from the source version's segments, so the path names the source.
        // That passes because copies stay with the same owner and versions are only soft-deleted;
        // copying across owners or purging versions needs a check on the segment prefix instead.
        var userId = User.GetUserId();
        var hash = await fileService.VersionBelongsToUserAsync(versionId, userId, ct);

        if (hash is null)
        {
            await Send.UnauthorizedAsync(ct);
            return;
        }

        await Send.OkAsync(cancellation: ct);
    }
}