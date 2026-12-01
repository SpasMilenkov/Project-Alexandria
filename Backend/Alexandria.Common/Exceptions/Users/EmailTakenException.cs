namespace Alexandria.Common.Exceptions.Users;

public sealed class EmailTakenException(string email)
    : ConflictException("Another account already uses this email address.", "Email")
{
    public string Email { get; } = email;
}
