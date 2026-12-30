using Alexandria.Data.Models;
using NpgsqlTypes;

namespace Alexandria.Repositories.Projections;

/// <summary>What deleted files and folders have in common, so both fit in one list.</summary>
internal sealed record TrashRow : ISearchableByName
{
    public required Guid Id { get; init; }
    public required bool IsDirectory { get; init; }
    public required string Name { get; init; }
    public required Guid? ParentId { get; init; }
    public required DateTime? DeletedAt { get; init; }
    public required string NormalizedName { get; init; }
    public required NpgsqlTsVector SearchVector { get; init; }
}
