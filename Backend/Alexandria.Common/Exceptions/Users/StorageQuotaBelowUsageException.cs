namespace Alexandria.Common.Exceptions.Users;

public class StorageQuotaBelowUsageException(long quotaBytes, long usedBytes)
    : InvalidInputException(
        $"Storage quota cannot be below current usage of {usedBytes} bytes.", "StorageQuotaBytes")
{
    public long QuotaBytes { get; } = quotaBytes;
    public long UsedBytes { get; } = usedBytes;
}