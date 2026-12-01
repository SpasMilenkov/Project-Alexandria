namespace Alexandria.Common.Exceptions.Users;

public class UserCreationException(string message, Dictionary<string, List<string>> fieldErrors)
    : InvalidInputException(message)
{
    public Dictionary<string, List<string>> FieldErrors { get; } = fieldErrors;

    public override IReadOnlyList<DomainError> Errors =>
    [
        .. FieldErrors.SelectMany(entry => entry.Value.Select(error => new DomainError(entry.Key, error))),
    ];
}