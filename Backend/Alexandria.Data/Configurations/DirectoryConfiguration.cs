using Alexandria.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Directory = Alexandria.Data.Models.Directory;

namespace Alexandria.Data.Configurations;

public class DirectoryConfiguration : IEntityTypeConfiguration<Directory>
{
    /// <summary>The unique index that rejects a second live folder with the same name in one place.</summary>
    public const string LiveNameIndex = "IX_Directories_LiveName";

    public void Configure(EntityTypeBuilder<Directory> builder)
    {
        builder.Property(e => e.Name)
            .HasMaxLength(ValidationConstants.StringLengths.MediumString)
            .HasColumnType($"varchar({ValidationConstants.StringLengths.MediumString})");

        builder.Property(e => e.IsStarred)
            .HasDefaultValue(false);

        builder.Property(e => e.NormalizedName)
            .HasComputedColumnSql(
                @"regexp_replace(
            lower(
                regexp_replace(
                    regexp_replace(
                        coalesce(""Name"", ''), 
                        '\.[^.]*$', ''
                    ), 
                    '[_\-()[\]]+', ' ', 'g'
                )
            ), 
            '\s+', ' ', 'g'
        )",
                stored: true);

        builder.Property(e => e.SearchVector)
            .HasComputedColumnSql(
                @"to_tsvector('simple', 
                regexp_replace(
                    regexp_replace(coalesce(""Name"", ''), '\.[^.]*$', ''),
                    '[_\-()[\]]+', ' ', 'g'
                )
            )",
                stored: true);

        builder.Property(e => e.UpdatedBy)
            .HasColumnType("uuid")
            .IsRequired(false);

        builder.Property(e => e.DirectFilesSize)
            .HasDefaultValue(0L)
            .ValueGeneratedOnAddOrUpdate();

        builder.Property(e => e.DirectFilesSize).Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Property(e => e.DirectFilesSize).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);

        // DateTime properties
        builder.Property(e => e.CreatedAt)
            .HasColumnType("timestamp with time zone")
            .IsRequired();

        builder.Property(e => e.UpdatedAt)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);

        builder.Property(e => e.DeletedAt)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);

        builder.HasOne(e => e.Parent).WithMany(e => e.Children).HasForeignKey(e => e.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Live folders in one place can't share a name. Trashed folders don't hold on to theirs, and
        // Home has no parent id, so without the nulls setting every folder there would count as
        // being in a different place.
        builder.HasIndex(e => new { e.OwnerId, e.ParentId, e.Name }, LiveNameIndex)
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("\"DeletedAt\" IS NULL");

        // Walking a folder tree also has to find trashed children, which the name index leaves out.
        builder.HasIndex(e => e.ParentId);
        builder.HasIndex(e => e.OwnerId);

        // One folder of each system kind per owner. Trashing is blocked for these folders, so
        // the filter doesn't need to look at DeletedAt.
        builder.HasIndex(e => new { e.OwnerId, e.SystemKind }, "IX_Directories_Owner_SystemKind")
            .IsUnique()
            .HasFilter("\"SystemKind\" IS NOT NULL");

        builder.HasIndex(e => e.NormalizedName)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops");

        builder.ToTable("Directories");
    }
}