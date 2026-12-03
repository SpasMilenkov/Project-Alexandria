using System.Linq.Expressions;
using Alexandria.Common;
using Alexandria.Common.Repositories;
using Alexandria.Common.Settings.Keys;
using Alexandria.Common.Settings.Values;
using Alexandria.Data.Models;
using Alexandria.Services.User.Settings;
using AwesomeAssertions;
using NSubstitute;
using Directory = Alexandria.Data.Models.Directory;
using DirectoryNotFoundException = Alexandria.Common.Exceptions.Directories.DirectoryNotFoundException;

namespace Alexandria.Tests.Unit.Settings;

public class NotesSettingsTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IDirectoryRepository _directories = Substitute.For<IDirectoryRepository>();
    private readonly IUserSettingsRepository _userSettings = Substitute.For<IUserSettingsRepository>();
    private readonly List<UserSettings> _added = [];

    public NotesSettingsTests()
    {
        _unitOfWork.Directories.Returns(_directories);
        _unitOfWork.UserSettings.Returns(_userSettings);

        _userSettings.AddAsync(Arg.Do<UserSettings>(_added.Add), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<UserSettings>());
    }

    private UserSettingsService CreateSut() => new(_unitOfWork);

    // Answers the folder check by running it against this one folder.
    private void GivenOnlyFolder(Directory folder)
    {
        _directories.ExistsAsync(Arg.Any<Expression<Func<Directory, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Expression<Func<Directory, bool>>>().Compile()(folder));
    }

    [Fact]
    public async Task SetNotes_ownLiveFolder_isSaved()
    {
        var folder = new Directory { Id = Guid.NewGuid(), Name = "Files", OwnerId = _userId };
        GivenOnlyFolder(folder);

        await CreateSut().SetNotesAsync(_userId, new NotesSettingsValue { AttachmentsFolderId = folder.Id }, _userId,
            TestContext.Current.CancellationToken);

        var saved = _added.Should().ContainSingle().Subject;
        saved.Key.Should().Be(UserSettingKeys.Notes);
        saved.Value.Should().Contain(folder.Id.ToString());
    }

    [Fact]
    public async Task SetNotes_someoneElsesFolder_isRefused()
    {
        var folder = new Directory { Id = Guid.NewGuid(), Name = "Files", OwnerId = Guid.NewGuid() };
        GivenOnlyFolder(folder);

        var act = () => CreateSut().SetNotesAsync(_userId,
            new NotesSettingsValue { AttachmentsFolderId = folder.Id }, _userId,
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<DirectoryNotFoundException>();
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task SetNotes_trashedFolder_isRefused()
    {
        var folder = new Directory
        {
            Id = Guid.NewGuid(),
            Name = "Files",
            OwnerId = _userId,
            DeletedAt = DateTime.UtcNow,
        };
        GivenOnlyFolder(folder);

        var act = () => CreateSut().SetNotesAsync(_userId,
            new NotesSettingsValue { AttachmentsFolderId = folder.Id }, _userId,
            TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<DirectoryNotFoundException>();
    }

    [Fact]
    public async Task SetNotes_noFolder_isSavedWithoutAFolderCheck()
    {
        await CreateSut().SetNotesAsync(_userId, new NotesSettingsValue(), _userId,
            TestContext.Current.CancellationToken);

        _added.Should().ContainSingle();
        await _directories.DidNotReceive().ExistsAsync(Arg.Any<Expression<Func<Directory, bool>>>(),
            Arg.Any<CancellationToken>());
    }
}
