namespace Alexandria.Data.Models.Enumerators;

/// <summary>
/// Why a folder upload leaves out a file whose name is already taken in its folder.
/// </summary>
public enum UploadSkipReason
{
    /// <summary>The file there has the same content.</summary>
    Unchanged = 1,

    /// <summary>
    /// The file there is encrypted, and a new version would be readable by the server. Whether the
    /// content is the same can't be told, because only the encrypted bytes are known.
    /// </summary>
    Encrypted = 2,
}
