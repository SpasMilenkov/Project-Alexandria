namespace Alexandria.Common.Exceptions.Users;

/// <summary>The change would leave nobody who can sign in as an administrator.</summary>
public sealed class LastAdminException()
    : ConflictException("This would leave no administrator who can sign in. Make someone else an administrator first.");
