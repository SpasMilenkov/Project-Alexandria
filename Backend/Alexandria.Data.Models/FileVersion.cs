using System.ComponentModel.DataAnnotations;
using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Data.Models;

public class FileVersion : IBase
{
    public Guid Id { get; set; }

    public byte[] ContentHash { get; set; } = [];

    [Range(ValidationConstants.FileConstants.MinFileSize,
        ValidationConstants.FileConstants.MaxFileSize,
        ErrorMessage = ValidationConstants.ErrorMessages.FileSizeRange)]
    public required long Size { get; set; }

    public required int VersionNumber { get; set; }

    //Presentation data
    public required string MimeType { get; set; }

    //Encryption state
    public bool IsEncrypted { get; set; }
    public byte[]? EncryptionIv { get; set; }
    public byte[]? EncryptionSalt { get; set; }
    public byte[]? IntegrityTag { get; set; }
    public string? EncryptionHint { get; set; }

    /// <summary>
    /// The function that derived the file key from its password. Null when the version is not
    /// encrypted.
    /// </summary>
    public KeyDerivation? KdfVersion { get; set; }

    /// <summary>
    /// Passes of the key derivation function (Argon2id's time cost).
    /// </summary>
    public int? IterationCount { get; set; }

    /// <summary>
    /// Memory the key derivation function used, in KiB (Argon2id's memory cost).
    /// </summary>
    public int? KdfMemoryKiB { get; set; }

    // Lifecycle
    public DateTime CreatedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    // Relations
    public Guid ContentObjectId { get; set; }
    public ContentObject ContentObject { get; set; } = null!;
    public Guid FileId { get; set; }
    public File File { get; set; } = null!;
    public ICollection<Preview> Previews { get; set; } = new List<Preview>();

    // Null until the worker has read the document's properties, and always null for types it
    // cannot read.
    public DocumentMetadata? DocumentMetadata { get; set; }
}