using System.Net;
using Alexandria.Data.Models;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Files;

public class ShareLinkTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Link_stopsWorkingWhenTheOwnersAccountIsDeleted()
    {
        var file = await SeedFileWithVersionAsync(f => f.WithName("shared.txt"));
        await using var db = Fixture.CreateDbContext();
        db.Set<SignedUrl>().Add(new SignedUrl
        {
            Id = Guid.NewGuid(),
            FileId = file.Id,
            Token = "shared-token",
            CreatorId = UserId,
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(Ct);

        (await Anon.GetAsync("/api/share/shared-token", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        await db.Users.Where(u => u.Id == UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTime.UtcNow), Ct);

        (await Anon.GetAsync("/api/share/shared-token", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Anon.GetAsync("/api/share/shared-token/download", Ct)).StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
    }
}
