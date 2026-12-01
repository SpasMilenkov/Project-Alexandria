using System.ComponentModel.DataAnnotations;

namespace Alexandria.Common.Exceptions.Home;

public sealed class HomeWidgetValidationException(IReadOnlyList<ValidationResult> results)
    : RuleViolationException("Invalid widget changes.")
{
    public IReadOnlyList<ValidationResult> Results { get; } = results;

    public override IReadOnlyList<DomainError> Errors =>
    [
        .. Results.SelectMany(result => result.MemberNames.Select(member =>
            new DomainError(member, result.ErrorMessage ?? Message))),
    ];
}