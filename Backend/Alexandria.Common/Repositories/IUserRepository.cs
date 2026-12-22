using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.StorageStats;
using Alexandria.Dto.Users;

namespace Alexandria.Common.Repositories;

public interface IUserRepository : IRepository<ApplicationUser>
{
    Task<PaginatedResult<UserDetailsDto>> GetUsersAsync(UserQueryDto query, CancellationToken ct = default);
    Task DeleteUsersAsync(Guid[] userIds, CancellationToken ct = default);

    /// <summary>Sum of designated quotas over live accounts, plus the account count.</summary>
    Task<(long TotalQuotaBytes, int UserCount)> GetTotalStorageQuotaAsync(CancellationToken ct = default);

    /// <summary>Every live account with its user name and storage quota.</summary>
    Task<IReadOnlyList<UserStorageQuotaRow>> GetStorageQuotasAsync(CancellationToken ct = default);

    /// <summary>Every live account except the system account, with its lockout end.</summary>
    Task<IReadOnlyList<AccountStateRow>> GetAccountStatesAsync(CancellationToken ct = default);

    /// <summary>Whether an administrator besides these users could sign in now: not deleted and not locked out.</summary>
    Task<bool> HasOtherActiveAdminAsync(Guid[] userIds, CancellationToken ct = default);

    Task<UserProfileDto?> GetUserProfileAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Totals about a live account's own library in one round trip. Null when the account is gone.</summary>
    Task<UserProfileStatsDto?> GetProfileStatsAsync(Guid userId, DateTime now, CancellationToken ct = default);

    /// <summary>Points a live account at a new avatar (or none). False when the account is gone.</summary>
    Task<bool> SetAvatarAsync(Guid userId, Guid? avatarId, CancellationToken ct = default);

    /// <summary>The account's onboarding step, or null when there is no live account with this id.</summary>
    Task<OnboardingStep?> GetOnboardingStatusAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Moves a live account from one onboarding step to the next in a single conditional update,
    /// so of two concurrent calls only one wins. False when the account was not at <paramref name="from"/>.
    /// </summary>
    Task<bool> AdvanceOnboardingAsync(Guid userId, OnboardingStep from, OnboardingStep to,
        CancellationToken ct = default);
}