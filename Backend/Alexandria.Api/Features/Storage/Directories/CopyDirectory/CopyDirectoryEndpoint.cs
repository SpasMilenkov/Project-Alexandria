using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Moves;
using FastEndpoints;

namespace Alexandria.Api.Features.Storage.Directories.CopyDirectory;

public sealed class CopyDirectoryRequest
{
    public Guid DirectoryId { get; set; }
    public Guid? DestinationId { get; set; }
}

public sealed class CopyDirectoryResponse
{
    /// <summary>The new folder, when its original's name was taken. Otherwise empty.</summary>
    public required IReadOnlyList<RenamedItemDto> Renamed { get; init; }
}

sealed class CopyDirectoryEndpoint(IDirectoryService directoryService)
    : Endpoint<CopyDirectoryRequest, CopyDirectoryResponse>
{
    public override void Configure()
    {
        Post("/directories/copy");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(CopyDirectoryRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        var renamed = await directoryService.CopyDirectoryAsync(req.DirectoryId, req.DestinationId, userId, ct);

        await Send.OkAsync(new CopyDirectoryResponse { Renamed = renamed }, ct);
    }
}