namespace Alexandria.Common.Exceptions.Preview;

/// <summary>The preview doesn't exist, has no owning file, or belongs to someone else.</summary>
public sealed class PreviewNotFoundException(Guid previewId)
    : NotFoundException($"Preview {previewId} was not found.")
{
    public Guid PreviewId { get; } = previewId;
}