namespace Alexandria.Common.Exceptions.Users;

public class UserNameTakenException(string userName)
    : ConflictException($"The username '{userName}' is already taken.", "UserName")
{
    public string UserName { get; } = userName;
}