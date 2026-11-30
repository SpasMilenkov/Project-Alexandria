namespace Alexandria.Repositories.Copying;

/// <summary>One file to copy, where its copy goes and the name it takes there.</summary>
internal sealed record FileCloneSource(Guid FileId, Guid? DestinationId, string Name);