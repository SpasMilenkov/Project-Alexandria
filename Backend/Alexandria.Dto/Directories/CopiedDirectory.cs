namespace Alexandria.Dto.Directories;

/// <summary>The folder a copy created at the destination, and the files copied into its tree.</summary>
public sealed record CopiedDirectory(Guid DirectoryId, IReadOnlyList<Guid> FileIds);