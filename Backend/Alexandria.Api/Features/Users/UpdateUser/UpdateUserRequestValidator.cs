using Alexandria.Api.Features.Users.CommonValidators;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Users.UpdateUser;

sealed class UpdateUserRequestValidator : Validator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("User ID is required.");

        RuleFor(x => x.Payload)
            .NotNull().WithMessage("Payload is required.");

        When(x => x.Payload != null, () =>
        {
            // A blank field means "keep the current value", matching the service.
            RuleFor(x => x.Payload.UserName)
                .ValidUserName()
                .When(x => !string.IsNullOrWhiteSpace(x.Payload.UserName));

            RuleFor(x => x.Payload.Email)
                .ValidEmail()
                .When(x => !string.IsNullOrWhiteSpace(x.Payload.Email));

            RuleFor(x => x.Payload.Role)
                .IsInEnum().WithMessage("Invalid role specified.")
                .When(x => x.Payload.Role.HasValue);

            RuleFor(x => x.Payload.StorageQuotaBytes)
                .GreaterThanOrEqualTo(0).WithMessage("Storage quota cannot be negative.")
                .When(x => x.Payload.StorageQuotaBytes.HasValue);
        });
    }
}