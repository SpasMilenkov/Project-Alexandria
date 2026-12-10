using AwesomeAssertions;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

public sealed class BackupPassphraseTests
{
    [Fact]
    public void Generate_isSixGroupsOfFiveFromTheUnambiguousLetters()
    {
        var passphrase = BackupPassphrase.Generate();

        passphrase.Should().MatchRegex("^[a-km-np-z2-9]{5}(-[a-km-np-z2-9]{5}){5}$");
        BackupPassphrase.Generate().Should().NotBe(passphrase);
    }

    [Fact]
    public void Matches_exactText_matches() =>
        BackupPassphrase.Matches("abcde-fghij-kmnpq-rstuv-wxyz2-34567", "abcde-fghij-kmnpq-rstuv-wxyz2-34567").Should().BeTrue();

    // Recovery uses the passphrase exactly as typed, so a copy in another form must be caught here.
    [Theory]
    [InlineData("ABCDE-FGHIJ-KMNPQ-RSTUV-WXYZ2-34567")]
    [InlineData("abcde fghij kmnpq rstuv wxyz2 34567")]
    [InlineData("abcdefghijkmnpqrstuvwxyz234567")]
    public void Matches_otherCaseOrSeparators_doesNotMatch(string typed) =>
        BackupPassphrase.Matches("abcde-fghij-kmnpq-rstuv-wxyz2-34567", typed).Should().BeFalse();

    [Fact]
    public void Matches_oneGroupMissing_doesNotMatch() =>
        BackupPassphrase.Matches("abcde-fghij-kmnpq-rstuv-wxyz2-34567", "abcde-fghij-kmnpq-rstuv-wxyz2").Should().BeFalse();

    [Theory]
    [InlineData("too-short")]
    [InlineData(" a passphrase with a space ")]
    public void Validate_refusesWhatCouldNotBeTheSavedOne(string typed) => BackupPassphrase.Validate(typed).Should().NotBeNull();
}
