namespace Alexandria.Common.Exceptions.Policies;

public sealed class InvalidPolicyParametersException : RuleViolationException
{
    public InvalidPolicyParametersException(Guid ruleId)
        : base($"Policy rule {ruleId} has invalid or missing parameters.", "Parameters")
    {
    }

    public InvalidPolicyParametersException(Guid ruleId, Exception inner)
        : base($"Policy rule {ruleId} parameters could not be deserialized.", "Parameters", inner)
    {
    }
}