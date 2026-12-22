using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Files.Streaming;
using FastEndpoints;

namespace Alexandria.Api.Features.Streaming.GetMusicLibrarySize;

internal sealed class GetMusicLibrarySizeEndpoint(IFileService fileService)
    : EndpointWithoutRequest<MusicLibrarySize>
{
    public override void Configure()
    {
        Get("/streaming/library-size");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = User.GetUserId();

        await Send.OkAsync(await fileService.GetMusicLibrarySizeAsync(userId, ct), ct);
    }
}
