namespace Alexandria.Common.Exceptions.Tags;

/// <summary>The tag doesn't exist or belongs to someone else.</summary>
public sealed class TagNotFoundException(Guid tagId)
    : NotFoundException($"Tag {tagId} was not found.")
{
    public Guid TagId { get; } = tagId;
}