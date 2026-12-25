using Alexandria.Common;
using Alexandria.Common.Exceptions.Users;
using Alexandria.Common.Seeding;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Extensions;
using Alexandria.Dto.Files;
using Alexandria.Dto.Users;
using Microsoft.AspNetCore.Identity;

namespace Alexandria.Services.User;

public class UserManagementService(
    UserManager<ApplicationUser> userManager,
    IUnitOfWork unitOfWork,
    IContentStorageService storageService)
    : IUserManagementService
{
    public async Task DeleteUsersAsync(Guid[] userIds, CancellationToken ct = default)
    {
        if (!await unitOfWork.Users.HasOtherActiveAdminAsync(userIds, ct))
            throw new LastAdminException();

        await unitOfWork.Users.DeleteUsersAsync(userIds, ct);
    }

    public async Task<PaginatedResult<UserDetailsDto>> GetUsersAsync(UserQueryDto query, CancellationToken ct = default)
    {
        return await unitOfWork.Users.GetUsersAsync(query, ct);
    }

    public async Task RestrictUserAsync(Guid userId, DateTime restrictionEndDate, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
                   ?? throw new UserNotFoundException(userId);

        if (await IsLastActiveAdminAsync(user, ct))
            throw new LastAdminException();

        user.LockoutStartedAt = DateTime.UtcNow;
        user.UpdatedAt = DateTime.UtcNow;

        var enableResult = await userManager.SetLockoutEnabledAsync(user, true);
        ThrowIfFailed(enableResult);

        var lockResult = await userManager.SetLockoutEndDateAsync(user, restrictionEndDate.ToUniversalTime());
        ThrowIfFailed(lockResult);

        await unitOfWork.RefreshTokens.RevokeUserTokensAsync(userId, ct);
    }

    public async Task LiftRestrictionAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
                   ?? throw new UserNotFoundException(userId);

        user.LockoutStartedAt = null;
        user.UpdatedAt = DateTime.UtcNow;

        // Identity refuses to change the end date of an account that cannot be locked.
        var enableResult = await userManager.SetLockoutEnabledAsync(user, true);
        ThrowIfFailed(enableResult);

        var liftResult = await userManager.SetLockoutEndDateAsync(user, null);
        ThrowIfFailed(liftResult);
    }

    public async Task<UserDetailsDto> UpdateUserAsync(Guid userId, UpdateUserDto dto, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
                   ?? throw new UserNotFoundException(userId);

        // Checked before anything is saved, so a refused role change doesn't keep the other edits.
        if (dto.Role.HasValue
            && dto.Role.Value != UserRole.Admin
            && await IsLastActiveAdminAsync(user, ct))
            throw new LastAdminException();

        if (!string.IsNullOrWhiteSpace(dto.UserName))
            user.UserName = dto.UserName;

        if (!string.IsNullOrWhiteSpace(dto.Email))
        {
            user.Email = dto.Email;
            user.NormalizedEmail = userManager.NormalizeEmail(dto.Email);
        }

        if (dto.StorageQuotaBytes.HasValue)
        {
            if (dto.StorageQuotaBytes.Value < 0)
                throw new StorageQuotaNegativeException();

            if (dto.StorageQuotaBytes.Value > 0)
            {
                var usage = await storageService.GetStorageBreakdown(userId, ct);
                if (dto.StorageQuotaBytes.Value < usage.UsedBytes)
                    throw new StorageQuotaBelowUsageException(dto.StorageQuotaBytes.Value, usage.UsedBytes);
            }

            user.StorageQuota = dto.StorageQuotaBytes.Value;
        }

        user.UpdatedAt = DateTime.UtcNow;

        var updateResult = await userManager.UpdateAsync(user);
        if (updateResult.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName)))
            throw new UserNameTakenException(user.UserName!);

        if (updateResult.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateEmail)))
            throw new EmailTakenException(user.Email!);

        ThrowIfFailed(updateResult);

        // Role swap — remove all current, assign new
        if (dto.Role.HasValue)
        {
            var currentRoles = await userManager.GetRolesAsync(user);
            var removeResult = await userManager.RemoveFromRolesAsync(user, currentRoles);
            ThrowIfFailed(removeResult);

            var addResult = await userManager.AddToRoleAsync(user, dto.Role.Value.ToString());
            ThrowIfFailed(addResult);
        }

        var assignedRole = (await userManager.GetRolesAsync(user)).FirstOrDefault();

        return new UserDetailsDto
        {
            Id = user.Id,
            UserName = user.UserName!,
            Email = user.Email!,
            IsLockedOut = await userManager.IsLockedOutAsync(user),
            Role = assignedRole != null ? Enum.Parse<UserRole>(assignedRole) : null,
            LockedOutStarted = user.LockoutStartedAt,
            CreatedAt = user.CreatedAt,
            UpdatedAt = user.UpdatedAt,
            DeletedAt = user.DeletedAt,
            StorageQuota = user.StorageQuota,
            AvatarUrl = AvatarPaths.Url(user.Id, user.AvatarId),
        };
    }


    private async Task<bool> IsLastActiveAdminAsync(ApplicationUser user, CancellationToken ct)
    {
        return await userManager.IsInRoleAsync(user, Roles.Admin)
               && !await unitOfWork.Users.HasOtherActiveAdminAsync([user.Id], ct);
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                string.Join(", ", result.Errors.Select(e => e.Description)));
    }

    public async Task<UserDetailsDto> CreateUserAsync(string username, string email, string password, UserRole userRole,
        long? storageQuotaBytes = null, CancellationToken ct = default)
    {
        var existingUser = await userManager.FindByEmailAsync(email);
        if (existingUser != null)
        {
            throw new UserCreationException("User with this email already exists", new()
            {
                ["Email"] = ["Email is already registered"]
            });
        }

        if (storageQuotaBytes.HasValue && storageQuotaBytes.Value < 0)
        {
            throw new UserCreationException("Invalid storage quota", new()
            {
                ["StorageQuotaBytes"] = ["Storage quota cannot be negative"]
            });
        }

        var user = new ApplicationUser
        {
            UserName = username,
            Email = email,
            EmailConfirmed = false,
            CreatedAt = DateTime.UtcNow,
            Name = username,
            StorageQuota = storageQuotaBytes ?? ApplicationUser.DefaultStorageQuotaBytes
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errors = result.Errors
                .GroupBy(e => e.Code.Contains("Password") ? "Password" :
                    e.Code.Contains("Email") ? "Email" :
                    e.Code.Contains("UserName") ? "UserName" : "General")
                .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToList());

            throw new UserCreationException("Registration failed", errors);
        }

        var roleResult = await userManager.AddToRoleAsync(user, userRole == UserRole.Admin ? Roles.Admin : Roles.User);

        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);

            throw new UserCreationException("Registration failed during role assignment",
                roleResult.Errors.ToDictionary(e => e.Code, e => new List<string> { e.Description }));
        }

        return user.ToDto();
    }

    public async Task<UserProfileDto> GetUserProfileAsync(Guid userId, CancellationToken ct = default)
    {
        return await unitOfWork.Users.GetUserProfileAsync(userId, ct) ??
               throw new UserNotFoundException(userId);
    }

    public async Task<UserProfileStatsDto> GetProfileStatsAsync(Guid userId, CancellationToken ct = default)
    {
        return await unitOfWork.Users.GetProfileStatsAsync(userId, DateTime.UtcNow, ct) ??
               throw new UserNotFoundException(userId);
    }

    public async Task<UserProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileDto dto,
        CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.DeletedAt is not null)
            throw new UserNotFoundException(userId);

        var userName = dto.UserName.Trim();

        if (!string.Equals(user.UserName, userName, StringComparison.Ordinal))
        {
            user.UpdatedAt = DateTime.UtcNow;
            user.UpdatedBy = userId;

            var result = await userManager.SetUserNameAsync(user, userName);
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName)))
                throw new UserNameTakenException(userName);

            ThrowIfFailed(result);
        }

        return await GetUserProfileAsync(userId, ct);
    }

    public async Task SetupProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var advanced = await unitOfWork.Users.AdvanceOnboardingAsync(
            userId, OnboardingStep.CompleteProfile, OnboardingStep.Tour, ct);

        if (advanced)
            return;

        var step = await unitOfWork.Users.GetOnboardingStatusAsync(userId, ct)
                   ?? throw new UserNotFoundException(userId);

        // An account already past this step keeps its place, so a retry after a lost response is
        // harmless; only one that hasn't set its password yet is refused.
        if (step == OnboardingStep.SetPassword)
            throw new OnboardingStepMismatchException(userId, OnboardingStep.CompleteProfile);
    }

    public async Task<OnboardingStep?> GetOnboardingStepAsync(Guid userId, CancellationToken ct)
    {
        return await unitOfWork.Users.GetOnboardingStatusAsync(userId, ct);
    }
}