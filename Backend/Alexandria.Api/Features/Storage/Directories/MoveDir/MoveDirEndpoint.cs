using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Storage.Directories.MoveDir;

public class MoveDirEndpoint(IDirectoryService dirService) : Endpoint<MoveDirRequest, MoveDirResponse>
{
    public override void Configure()
    {
        Post("/directories/move");
        Description(x => x.WithTags("Directories"));
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(MoveDirRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        var renamed = await dirService.MoveDirectoryAsync(req.DirectoryIds, req.DestinationId, userId, req.Names, ct);

        await Send.OkAsync(new MoveDirResponse { Renamed = renamed }, ct);
    }
}