namespace Alexandria.Common.Exceptions.Users;

public sealed class StorageQuotaNegativeException()
    : InvalidInputException("Storage quota cannot be negative.", "StorageQuotaBytes");