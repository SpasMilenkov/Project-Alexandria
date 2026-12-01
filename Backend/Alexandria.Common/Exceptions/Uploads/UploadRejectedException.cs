namespace Alexandria.Common.Exceptions.Uploads;

/// <summary>
/// An uploaded image or cover can't be used: wrong format, too large, or not allowed for the file.
/// </summary>
public sealed class UploadRejectedException(string reason)
    : InvalidInputException(reason, "file");