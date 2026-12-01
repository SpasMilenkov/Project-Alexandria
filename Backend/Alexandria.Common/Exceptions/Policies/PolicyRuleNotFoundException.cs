namespace Alexandria.Common.Exceptions.Policies;

public sealed class PolicyRuleNotFoundException(Guid ruleId)
    : NotFoundException($"Policy rule {ruleId} was not found.");