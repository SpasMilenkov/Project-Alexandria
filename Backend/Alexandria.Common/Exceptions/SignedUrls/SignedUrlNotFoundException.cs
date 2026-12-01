namespace Alexandria.Common.Exceptions.SignedUrls;

/// <summary>The token stays out of the message so logs don't carry a working link.</summary>
public sealed class SignedUrlNotFoundException()
    : NotFoundException("The shared file link was not found.");