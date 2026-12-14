using Alexandria.Data.Models.Enumerators;
using Microsoft.AspNetCore.Identity;

namespace Alexandria.Data.Models;

public class ApplicationUser : IdentityUser<Guid>, IBase
{
    /// <summary>
    /// Default quota for new accounts, in bytes: 10 GB, counted in 1000s like every size the apps
    /// show. 0 means unlimited.
    /// </summary>
    public const long DefaultStorageQuotaBytes = 10_000_000_000L;

    public required string Name { get; set; }
    public DateTime? LockoutStartedAt { get; set; }
    public OnboardingStep OnboardinStep { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public long StorageQuota { get; set; }

    /// <summary>Current profile picture. Each upload gets a fresh id, so its public URL never changes bytes.</summary>
    public Guid? AvatarId { get; set; }
}