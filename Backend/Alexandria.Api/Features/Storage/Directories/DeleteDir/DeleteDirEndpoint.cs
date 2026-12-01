using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Storage.Directories.DeleteDir;

public class DeleteDirEndpoint(IDirectoryService dirService) : Endpoint<DeleteDirRequest>
{
    public override void Configure()
    {
        Delete("/directories/{id}");
        Description(x => x.WithTags("Directories"));
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(DeleteDirRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        await dirService.DeleteDirectoryAsync(req.Id, userId, req.Force, ct);
        await Send.OkAsync(cancellation: ct);
    }
}