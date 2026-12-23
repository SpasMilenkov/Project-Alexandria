using Alexandria.Common.Exceptions.Users;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Users;

namespace Alexandria.Common.Services;

public interface IUserManagementService
{
    Task<UserDetailsDto> CreateUserAsync(string username, string email, string password, UserRole userRole,
        long? storageQuotaBytes = null, CancellationToken ct = default);

    Task<PaginatedResult<UserDetailsDto>> GetUsersAsync(UserQueryDto query, CancellationToken ct = default);

    /// <exception cref="LastAdminException">Deleting them would leave no administrator who can sign in.</exception>
    Task DeleteUsersAsync(Guid[] userIds, CancellationToken ct = default);

    /// <exception cref="UserNotFoundException">No account has this id.</exception>
    /// <exception cref="StorageQuotaNegativeException">The quota is below zero.</exception>
    /// <exception cref="StorageQuotaBelowUsageException">The quota is below what the user already stores.</exception>
    /// <exception cref="UserNameTakenException">Another account already uses the name.</exception>
    /// <exception cref="EmailTakenException">Another account already uses the email address.</exception>
    /// <exception cref="LastAdminException">The role change would leave no administrator who can sign in.</exception>
    Task<UserDetailsDto> UpdateUserAsync(Guid userId, UpdateUserDto dto, CancellationToken ct = default);

    /// <summary>Keeps the account from signing in until the date and ends its sessions.</summary>
    /// <exception cref="UserNotFoundException">No account has this id.</exception>
    /// <exception cref="LastAdminException">The restriction would leave no administrator who can sign in.</exception>
    Task RestrictUserAsync(Guid userId, DateTime restrictionEndDate, CancellationToken ct = default);

    /// <summary>Lets the account sign in again. Also succeeds when it has no restriction.</summary>
    /// <exception cref="UserNotFoundException">No account has this id.</exception>
    Task LiftRestrictionAsync(Guid userId, CancellationToken ct = default);

    Task<UserProfileDto> GetUserProfileAsync(Guid userId, CancellationToken ct = default);

    Task<UserProfileStatsDto> GetProfileStatsAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Renames the account the caller is signed in as.</summary>
    /// <exception cref="UserNameTakenException">Another account already uses the name.</exception>
    Task<UserProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileDto dto, CancellationToken ct = default);

    /// <summary>Moves the account from the profile step to the tour. A repeat once it has moved on does nothing.</summary>
    /// <exception cref="UserNotFoundException">No live account has this id.</exception>
    /// <exception cref="OnboardingStepMismatchException">The account hasn't set its password yet.</exception>
    Task SetupProfileAsync(Guid userId, CancellationToken ct = default);
    Task<OnboardingStep?> GetOnboardingStepAsync(Guid userId, CancellationToken ct);
}