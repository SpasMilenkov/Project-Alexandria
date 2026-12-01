using FluentValidation;

namespace Alexandria.Api.Features.Users.CommonValidators;

/// <summary>
/// Username and email rules shared by every endpoint that sets them, so an account an admin can
/// create is one its owner can also rename to, and both match the frontend schemas.
/// </summary>
public static class AccountRuleExtensions
{
    public const int UserNameMinLength = 2;
    public const int UserNameMaxLength = 50;
    public const int EmailMaxLength = 256;

    private const string UserNamePattern = "^[a-zA-Z0-9_.-]+$";

    public static IRuleBuilderOptions<T, string?> ValidUserName<T>(this IRuleBuilder<T, string?> rule) =>
        rule
            .NotEmpty().WithMessage("Username is required.")
            .MinimumLength(UserNameMinLength)
            .WithMessage($"Username must be at least {UserNameMinLength} characters.")
            .MaximumLength(UserNameMaxLength)
            .WithMessage($"Username cannot exceed {UserNameMaxLength} characters.")
            .Matches(UserNamePattern)
            .WithMessage("Username can only contain letters, numbers, underscores, dots and hyphens.");

    public static IRuleBuilderOptions<T, string?> ValidEmail<T>(this IRuleBuilder<T, string?> rule) =>
        rule
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("A valid email address is required.")
            .MaximumLength(EmailMaxLength).WithMessage($"Email cannot exceed {EmailMaxLength} characters.");
}
