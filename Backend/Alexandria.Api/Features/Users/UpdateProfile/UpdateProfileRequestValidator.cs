using Alexandria.Api.Features.Users.CommonValidators;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Users.UpdateProfile;

sealed class UpdateProfileRequestValidator : Validator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.UserName).ValidUserName();
    }
}
