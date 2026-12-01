using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Users;
using FastEndpoints;

namespace Alexandria.Api.Features.Users.UpdateProfile;

sealed class UpdateProfileRequest
{
    public string UserName { get; set; } = string.Empty;
}

sealed class UpdateProfileEndpoint(IUserManagementService userManagementService)
    : Endpoint<UpdateProfileRequest, UserProfileDto>
{
    public override void Configure()
    {
        Patch("/users/profile");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(UpdateProfileRequest req, CancellationToken ct)
    {
        var profile = await userManagementService.UpdateProfileAsync(
            User.GetUserId(),
            new UpdateProfileDto { UserName = req.UserName },
            ct);

        await Send.OkAsync(profile, ct);
    }
}