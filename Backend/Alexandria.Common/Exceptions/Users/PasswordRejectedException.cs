namespace Alexandria.Common.Exceptions.Users;

/// <summary>The account system refused the new password, with one reason per rule it broke.</summary>
public sealed class PasswordRejectedException(IReadOnlyList<string> reasons)
    : RuleViolationException("The new password doesn't meet the password rules.", "NewPassword")
{
    public IReadOnlyList<string> Reasons { get; } = reasons;

    public override IReadOnlyList<DomainError> Errors
    {
        get
        {
            if (Reasons.Count == 0)
                return base.Errors;

            return [.. Reasons.Select(reason => new DomainError(Field, reason))];
        }
    }
}