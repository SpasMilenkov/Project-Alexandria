using System.Linq.Expressions;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Repositories;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Tests.Unit.Repositories;

public class PlaylistSortQueryTests
{
    private static AlexandriaDbContext TranslationContext()
    {
        var options = new DbContextOptionsBuilder<AlexandriaDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only;Username=postgres;Password=postgres")
            .Options;
        return new AlexandriaDbContext(options);
    }

    private static Expression<Func<PlaylistItem, bool>> IsListed => PlaylistRepository.IsListed([Guid.NewGuid()]);

    [Fact]
    public void ApplySort_name_ascending_orders_by_name()
    {
        using var context = TranslationContext();

        var sql = PlaylistRepository
            .ApplySort(context.Playlists, IsListed, PlaylistSort.Name, SortDirection.Asc)
            .ToQueryString();

        sql.Should().Contain("ORDER BY p.\"Name\", p.\"CreatedAt\" DESC");
    }

    [Fact]
    public void ApplySort_name_descending_flips_the_primary_key()
    {
        using var context = TranslationContext();

        var sql = PlaylistRepository
            .ApplySort(context.Playlists, IsListed, PlaylistSort.Name, SortDirection.Desc)
            .ToQueryString();

        sql.Should().Contain("ORDER BY p.\"Name\" DESC, p.\"CreatedAt\" DESC");
    }

    [Fact]
    public void ApplySort_newest_ascending_orders_by_created_at()
    {
        using var context = TranslationContext();

        var sql = PlaylistRepository
            .ApplySort(context.Playlists, IsListed, PlaylistSort.Newest, SortDirection.Asc)
            .ToQueryString();

        sql.Should().Contain("ORDER BY p.\"CreatedAt\"");
        sql.Should().NotContain("\"CreatedAt\" DESC");
    }

    [Fact]
    public void ApplySort_newest_descending_orders_by_created_at_descending()
    {
        using var context = TranslationContext();

        var sql = PlaylistRepository
            .ApplySort(context.Playlists, IsListed, PlaylistSort.Newest, SortDirection.Desc)
            .ToQueryString();

        sql.Should().Contain("ORDER BY p.\"CreatedAt\" DESC");
    }

    [Fact]
    public void ApplySort_track_count_ascending_orders_by_item_count()
    {
        using var context = TranslationContext();

        var sql = PlaylistRepository
            .ApplySort(context.Playlists, IsListed, PlaylistSort.TrackCount, SortDirection.Asc)
            .ToQueryString();

        sql.Should().Contain("count(*)::int");
        sql.Should().Contain(")), p.\"Name\"");
    }

    [Fact]
    public void ApplySort_track_count_descending_flips_the_primary_key()
    {
        using var context = TranslationContext();

        var sql = PlaylistRepository
            .ApplySort(context.Playlists, IsListed, PlaylistSort.TrackCount, SortDirection.Desc)
            .ToQueryString();

        sql.Should().Contain("count(*)::int");
        sql.Should().Contain(")) DESC, p.\"Name\"");
    }

    [Theory]
    [InlineData(PlaylistSort.Newest, SortDirection.Asc)]
    [InlineData(PlaylistSort.Newest, SortDirection.Desc)]
    [InlineData(PlaylistSort.Name, SortDirection.Asc)]
    [InlineData(PlaylistSort.Name, SortDirection.Desc)]
    [InlineData(PlaylistSort.TrackCount, SortDirection.Asc)]
    [InlineData(PlaylistSort.TrackCount, SortDirection.Desc)]
    public void ApplySort_starred_first_only_prepends_the_starred_group(PlaylistSort sort, SortDirection direction)
    {
        using var context = TranslationContext();

        var plainOrder = OrderByClause(
            PlaylistRepository.ApplySort(context.Playlists, IsListed, sort, direction));
        var starredOrder = OrderByClause(
            PlaylistRepository.ApplySort(context.Playlists, IsListed, sort, direction, starredFirst: true));

        plainOrder.Should().NotContain("IsStarred");
        starredOrder.Should().Be($"p.\"IsStarred\" DESC, {plainOrder}");
    }

    private static string OrderByClause(IQueryable<Playlist> playlists)
    {
        const string keyword = "ORDER BY ";
        var sql = playlists.ToQueryString();

        return sql[(sql.IndexOf(keyword, StringComparison.Ordinal) + keyword.Length)..];
    }
}