using AwesomeAssertions;
using Builder.Backups;
using Builder.Updates.Models;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class UpdateFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-update-folder-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(UpdatePhase.Preparing, false)]
    [InlineData(UpdatePhase.Switching, true)]
    [InlineData(UpdatePhase.GoingBack, true)]
    // The old version has its data back, and a restore may be what gets it to start
    [InlineData(UpdatePhase.Restored, false)]
    [InlineData(UpdatePhase.Opening, true)]
    [InlineData(UpdatePhase.Finished, false)]
    public void RequireSettled_refusesWhileGoingBackOrFinishingCouldUndoIt(UpdatePhase phase, bool refused)
    {
        new UpdateFolder(_root).Save(new UpdateRecord
        {
            Phase = phase, Project = "p", From = "0.1.0", To = "0.2.0", StartedAt = DateTimeOffset.UnixEpoch, HelperImage = "image", Services = [],
        });

        var action = () => UpdateFolder.RequireSettled(_root);

        if (refused)
        {
            action.Should().Throw<BackupException>().WithMessage("*Update Alexandria*");
        }
        else
        {
            action.Should().NotThrow();
        }
    }

    [Fact]
    public void RequireSettled_neverUpdated_isFine()
    {
        var action = () => UpdateFolder.RequireSettled(_root);

        action.Should().NotThrow();
        Directory.GetFileSystemEntries(_root).Should().BeEmpty();
    }
}
