using System.Text;
using AwesomeAssertions;
using Builder.Backups;

namespace Builder.Tests.Backups;

public class BackupNameTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 8, 20, 30, 5, TimeSpan.FromHours(2));

    [Theory]
    [InlineData(null, "alexandria-local-20261208T183005Z")]
    [InlineData("  ", "alexandria-local-20261208T183005Z")]
    [InlineData("Before Postgres 18", "alexandria-local-20261208T183005Z-before-postgres-18")]
    [InlineData("../../etc: a/b \"c\"!", "alexandria-local-20261208T183005Z-etc-a-b-c")]
    [InlineData("Преди ъпгрейда", "alexandria-local-20261208T183005Z-преди-ъпгрейда")]
    public void FolderFor_usesProjectUtcTimeAndSimplifiedName(string? name, string expected)
    {
        BackupName.FolderFor("alexandria-local", CreatedAt, name).Should().Be(expected);
    }

    [Fact]
    public void FolderFor_longestNameInAWideScript_fitsAFileSystem()
    {
        var name = string.Concat(Enumerable.Repeat("漢", BackupName.MaxLength));

        BackupName.Validate(name).Should().BeNull();
        Encoding.UTF8.GetByteCount(BackupName.FolderFor(new string('p', 63), CreatedAt, name)).Should().BeLessThanOrEqualTo(255);
    }

    [Theory]
    [InlineData("!!!")]
    [InlineData("two\nlines")]
    [InlineData("This name goes on for so long that it is more than sixty characters")]
    public void Validate_unusableName_explainsWhy(string name)
    {
        BackupName.Validate(name).Should().NotBeNull();
    }
}
