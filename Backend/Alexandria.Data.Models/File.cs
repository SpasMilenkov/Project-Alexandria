using System.ComponentModel.DataAnnotations;
using NpgsqlTypes;

namespace Alexandria.Data.Models;

public class File : IBase, ISearchableByName
{
    [Required(ErrorMessage = ValidationConstants.ErrorMessages.Required)]
    [StringLength(ValidationConstants.StringLengths.MediumString)]
    public required string Name { get; set; }

    [Required(ErrorMessage = ValidationConstants.ErrorMessages.Required)]
    [StringLength(ValidationConstants.StringLengths.MediumString)]
    public required string MimeType { get; set; }

    public NpgsqlTsVector SearchVector { get; set; } = null!;
    public string NormalizedName { get; set; } = null!;
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Where the file sits on the photo timeline: the camera's wall clock from the newest version
    /// that has one, otherwise <see cref="CreatedAt"/>. Null keeps the file out of the gallery
    /// (not a photo, or the current version is encrypted). A database trigger owns it because
    /// many unrelated writes switch the current version, so EF never writes it.
    /// </summary>
    public DateTime? GalleryDate { get; set; }

    public Guid Id { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public bool IsStarred { get; set; }

    [StringLength(ValidationConstants.StringLengths.UserId)]
    public Guid? UpdatedBy { get; set; }

    public ICollection<FileTag> FileTags { get; set; } = new List<FileTag>();
    public ICollection<SignedUrl> SignedUrls { get; set; } = new List<SignedUrl>();

    public ApplicationUser Owner { get; set; } = null!;
    public Guid OwnerId { get; set; }
    public Directory? Directory { get; set; }
    public Guid? DirectoryId { get; set; }

    public Guid? CurrentVersionId { get; set; }
    public FileVersion CurrentVersion { get; set; } = null!;
    public ICollection<FileVersion> Versions { get; set; } = [];
    public MediaMetadata? MediaMetadata { get; set; }
}