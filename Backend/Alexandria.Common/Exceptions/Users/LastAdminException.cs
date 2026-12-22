namespace Alexandria.Common.Exceptions.Users;

/// <summary>The change would leave nobody who can sign in as an administrator.</summary>
public sealed class LastAdminException(Guid userId)
    : ConflictException(
        "This is the only administrator who can sign in. Make someone else an administrator first.", "Role")
{
    public Guid UserId { get; } = userId;
}
