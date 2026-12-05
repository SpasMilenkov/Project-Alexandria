namespace Alexandria.Dto.StorageStats;

/// <summary>A live account as the storage ranking needs it: who it is and how much it may store.</summary>
public sealed record UserStorageQuotaRow(Guid Id, string? UserName, long StorageQuota);
