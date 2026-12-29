namespace Alexandria.Dto.Moves;

/// <summary>A file or folder that got another name in the folder it was moved or copied to.</summary>
public sealed record RenamedItemDto
{
    public required Guid Id { get; init; }

    /// <summary>The name it would have there, had no other item been using it.</summary>
    public required string OldName { get; init; }

    public required string Name { get; init; }
}
