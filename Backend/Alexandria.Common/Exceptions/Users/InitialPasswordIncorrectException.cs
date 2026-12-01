namespace Alexandria.Common.Exceptions.Users;

public sealed class InitialPasswordIncorrectException()
    : InvalidInputException("The temporary password is incorrect.", "InitialPassword");