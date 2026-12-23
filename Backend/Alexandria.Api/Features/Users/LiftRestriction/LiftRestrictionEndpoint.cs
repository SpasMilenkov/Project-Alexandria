using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Users.LiftRestriction;

sealed class LiftRestrictionRequest
{
    public Guid UserId { get; set; }
}

sealed class LiftRestrictionEndpoint(IUserManagementService userManagementService) : Endpoint<LiftRestrictionRequest>
{
    public override void Configure()
    {
        Delete("/users/{userId}/restriction");
        Policies(Common.Auth.Policies.RequireAdmin);
    }

    public override async Task HandleAsync(LiftRestrictionRequest req, CancellationToken ct)
    {
        await userManagementService.LiftRestrictionAsync(req.UserId, ct);

        await Send.OkAsync(new { Message = "Restriction lifted successfully" }, ct);
    }
}
