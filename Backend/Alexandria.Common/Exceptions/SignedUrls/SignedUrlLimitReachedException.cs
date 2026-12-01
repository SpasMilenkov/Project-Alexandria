namespace Alexandria.Common.Exceptions.SignedUrls;

/// <summary>The link has been downloaded as many times as its owner allowed.</summary>
public sealed class SignedUrlLimitReachedException()
    : LimitReachedException("This link has reached its download limit.");