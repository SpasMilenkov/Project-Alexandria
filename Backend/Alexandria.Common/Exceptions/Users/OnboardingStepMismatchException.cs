using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Common.Exceptions.Users;

public class OnboardingStepMismatchException(Guid userId, OnboardingStep expected)
    : ConflictException($"This account is not at the {expected} onboarding step.")
{
    public Guid UserId { get; } = userId;
    public OnboardingStep Expected { get; } = expected;
}