namespace Alexandria.Common.Exceptions.SignedUrls;

/// <summary>
/// A revoked link surfaces as not found. The token stays out of the message so logs don't carry
/// the link.
/// </summary>
public class SignedUrlRevokedException()
    : NotFoundException("The shared file link has been revoked.");