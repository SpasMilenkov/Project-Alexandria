using Alexandria.Api.Features.Users.CommonValidators;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Users.CreateUser;

sealed class CreateUserValidator : Validator<CreateUserRequest>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.Username).ValidUserName();

        RuleFor(x => x.Email).ValidEmail();

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters")
            .MaximumLength(100).WithMessage("Password must not exceed 100 characters")
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter")
            .Matches("[0-9]").WithMessage("Password must contain at least one number")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one special character");

        RuleFor(x => x.Role)
            .IsInEnum().WithMessage("Invalid user role specified");

        RuleFor(x => x.StorageQuotaBytes)
            .GreaterThanOrEqualTo(0).WithMessage("Storage quota cannot be negative")
            .When(x => x.StorageQuotaBytes.HasValue);
    }
}