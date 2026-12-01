namespace Alexandria.Common.Exceptions.Users;

public class UserNotFoundException(Guid userId)
    : NotFoundException($"User {userId} not found.")
{
    public Guid UserId { get; } = userId;
}