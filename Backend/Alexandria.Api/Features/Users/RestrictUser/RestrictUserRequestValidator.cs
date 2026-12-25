using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Users.RestrictUser;

sealed class RestrictUserRequestValidator : Validator<RestrictUserRequest>
{
    public RestrictUserRequestValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("User ID is required.");

        // One validator serves every request, so the current time has to be read inside the rule.
        RuleFor(x => x.LockoutEndDate)
            .NotEmpty().WithMessage("Lockout end date is required.")
            .Must(endsAt => endsAt > DateTimeOffset.UtcNow).WithMessage("Lockout end date must be in the future.");
    }
}