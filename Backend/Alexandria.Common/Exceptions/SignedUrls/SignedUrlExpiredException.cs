namespace Alexandria.Common.Exceptions.SignedUrls;

/// <summary>
/// The link is past its expiry date. It surfaces as not found, like a link that never existed.
/// The token stays out of the message so logs don't carry a working link.
/// </summary>
public sealed class SignedUrlExpiredException()
    : NotFoundException("The shared file link has expired.");