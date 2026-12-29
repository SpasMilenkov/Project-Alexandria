using System.Linq.Expressions;
using Alexandria.Common;
using Alexandria.Common.Audit;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Dto.Moves;
using Alexandria.Dto.Policies;
using Alexandria.Services.Storage.Directories;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Unit.Policies;

public class MoveBackfillTriggerTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _destinationId = Guid.NewGuid();

    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IFileRepository _files = Substitute.For<IFileRepository>();
    private readonly IDirectoryRepository _directories = Substitute.For<IDirectoryRepository>();
    private readonly IDirectoryPolicyRepository _policies = Substitute.For<IDirectoryPolicyRepository>();
    private readonly IDirectoryService _directoryLookup = Substitute.For<IDirectoryService>();
    private readonly IPolicyBackfillQueue _backfillQueue = Substitute.For<IPolicyBackfillQueue>();

    private readonly DirectoryPolicyDto _policy = new() { Id = Guid.NewGuid(), InheritedByChildren = true };
    private readonly DirectoryPolicyDto _otherPolicy = new() { Id = Guid.NewGuid(), InheritedByChildren = true };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public MoveBackfillTriggerTests()
    {
        _unitOfWork.Files.Returns(_files);
        _unitOfWork.Directories.Returns(_directories);
        _unitOfWork.DirectoryPolicies.Returns(_policies);

        _directoryLookup.DirectoryExistsWithOwnershipAsync(_destinationId, _userId, Arg.Any<CancellationToken>())
            .Returns(true);
    }

    private Services.Storage.FileService CreateFileService() => new(
        _unitOfWork,
        _directoryLookup,
        Substitute.For<IOutbox>(),
        Substitute.For<IAuditWriter>(),
        _backfillQueue,
        Substitute.For<ILogger<Services.Storage.FileService>>());

    private DirectoryService CreateDirectoryService() => new(_unitOfWork, _backfillQueue);

    private Task NothingQueued()
        => _backfillQueue.DidNotReceiveWithAnyArgs().EnqueuePolicyAsync(default!, default, default, default, default);

    private File FileIn(Guid? directoryId) => new()
    {
        Id = Guid.NewGuid(),
        Name = "track.mp3",
        MimeType = "audio/mpeg",
        DirectoryId = directoryId,
        OwnerId = _userId,
    };

    private void GivenFilesBeingMoved(params File[] files)
    {
        _files.FindAsync(Arg.Any<Expression<Func<File, bool>>>(), Arg.Any<CancellationToken>()).Returns(files);
    }

    private void GivenMovableFolders(params Guid[] ids)
    {
        _directories.FindAsync(Arg.Any<Expression<Func<Directory, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(ids.Select(id => new Directory { Id = id, Name = "moved", OwnerId = _userId }));
        GivenTheMoveChanges(ids);
    }

    private void GivenTheMoveChanges(params Guid[] ids)
    {
        _directories.MoveDirectoriesAsync(Arg.Any<Guid[]>(), Arg.Any<Guid?>(), _userId,
                Arg.Any<IReadOnlyDictionary<Guid, string>?>(), Arg.Any<CancellationToken>())
            .Returns(new MovedDirectories { Ids = ids, Renamed = [] });
    }

    private void GivenInheritedPolicy(Guid folderId, DirectoryPolicyDto? before, DirectoryPolicyDto? after)
    {
        _policies.ResolveInheritedPolicyAboveAsync(folderId, Arg.Any<CancellationToken>()).Returns(before, after);
    }

    private static bool IsExactly(IReadOnlyList<Guid>? ids, params Guid[] expected)
        => ids != null && ids.Count == expected.Length && expected.All(ids.Contains);

    [Fact]
    public async Task MoveFiles_intoAFolderUnderAnotherPolicy_sweepsOnlyTheMovedFilesBeforeCommit()
    {
        var source = Guid.NewGuid();
        var first = FileIn(source);
        var second = FileIn(source);
        GivenFilesBeingMoved(first, second);

        _policies.ResolveEffectivePolicyAsync(_destinationId, Arg.Any<CancellationToken>()).Returns(_policy);
        _policies.ResolveEffectivePolicyAsync(source, Arg.Any<CancellationToken>()).Returns(_otherPolicy);

        await CreateFileService().MoveFilesAsync([first.Id, second.Id], _destinationId, _userId, ct: Ct);

        Received.InOrder(() =>
        {
            _files.MoveFilesAsync(Arg.Any<Guid[]>(), _destinationId, _userId, null, Arg.Any<CancellationToken>());
            _backfillQueue.EnqueuePolicyAsync(_policy, Arg.Any<DateTimeOffset>(),
                Arg.Is<IReadOnlyList<Guid>?>(ids => ids == null),
                Arg.Is<IReadOnlyList<Guid>?>(ids => IsExactly(ids, first.Id, second.Id)),
                Arg.Any<CancellationToken>());
            _unitOfWork.CommitAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task MoveFiles_withinTheSamePolicy_queuesNothing()
    {
        var source = Guid.NewGuid();
        var file = FileIn(source);
        GivenFilesBeingMoved(file);

        _policies.ResolveEffectivePolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_policy);

        await CreateFileService().MoveFilesAsync([file.Id], _destinationId, _userId, ct: Ct);

        await NothingQueued();
    }

    [Fact]
    public async Task MoveFiles_fromSeveralFolders_leavesOutTheOnesAlreadyUnderThatPolicy()
    {
        var samePolicyFolder = Guid.NewGuid();
        var alreadyCovered = FileIn(samePolicyFolder);
        var fromRoot = FileIn(null);
        GivenFilesBeingMoved(alreadyCovered, fromRoot);

        _policies.ResolveEffectivePolicyAsync(_destinationId, Arg.Any<CancellationToken>()).Returns(_policy);
        _policies.ResolveEffectivePolicyAsync(samePolicyFolder, Arg.Any<CancellationToken>()).Returns(_policy);

        await CreateFileService().MoveFilesAsync([alreadyCovered.Id, fromRoot.Id], _destinationId, _userId, ct: Ct);

        await _backfillQueue.Received(1).EnqueuePolicyAsync(_policy, Arg.Any<DateTimeOffset>(),
            Arg.Any<IReadOnlyList<Guid>?>(),
            Arg.Is<IReadOnlyList<Guid>?>(ids => IsExactly(ids, fromRoot.Id)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveFiles_intoAFolderWithoutAPolicy_queuesNothing()
    {
        GivenFilesBeingMoved(FileIn(Guid.NewGuid()));

        await CreateFileService().MoveFilesAsync([Guid.NewGuid()], _destinationId, _userId, ct: Ct);

        await NothingQueued();
    }

    [Fact]
    public async Task MoveFiles_toTheRoot_doesNotLookForAPolicy()
    {
        await CreateFileService().MoveFilesAsync([Guid.NewGuid()], null, _userId, ct: Ct);

        await _files.DidNotReceiveWithAnyArgs().FindAsync(default!, default);
        await _policies.DidNotReceiveWithAnyArgs().ResolveEffectivePolicyAsync(default, default);
        await NothingQueued();
    }

    [Fact]
    public async Task MoveDirectory_underADifferentInheritedPolicy_sendsOnlyTheMovedRoot()
    {
        var moved = Guid.NewGuid();
        GivenMovableFolders(moved);
        GivenInheritedPolicy(moved, before: _otherPolicy, after: _policy);

        await CreateDirectoryService().MoveDirectoryAsync([moved], _destinationId, _userId, ct: Ct);

        Received.InOrder(() =>
        {
            _directories.MoveDirectoriesAsync(Arg.Any<Guid[]>(), _destinationId, _userId, null,
                Arg.Any<CancellationToken>());
            _backfillQueue.EnqueuePolicyAsync(_policy, Arg.Any<DateTimeOffset>(),
                Arg.Is<IReadOnlyList<Guid>?>(ids => IsExactly(ids, moved)),
                Arg.Is<IReadOnlyList<Guid>?>(ids => ids == null),
                Arg.Any<CancellationToken>());
            _unitOfWork.CommitAsync(Arg.Any<CancellationToken>());
        });

        // The worker expands the tree, so the message never carries it
        await _directories.DidNotReceiveWithAnyArgs().GetSubtreeAsync(default!, default);
    }

    [Fact]
    public async Task MoveDirectory_siblings_lookUpThePolicyAboveOncePerParent()
    {
        var parent = Guid.NewGuid();
        var first = new Directory { Id = Guid.NewGuid(), Name = "a", OwnerId = _userId, ParentId = parent };
        var second = new Directory { Id = Guid.NewGuid(), Name = "b", OwnerId = _userId, ParentId = parent };
        var elsewhere = new Directory { Id = Guid.NewGuid(), Name = "c", OwnerId = _userId, ParentId = Guid.NewGuid() };
        _directories.FindAsync(Arg.Any<Expression<Func<Directory, bool>>>(), Arg.Any<CancellationToken>())
            .Returns([first, second, elsewhere]);
        GivenTheMoveChanges(first.Id, second.Id, elsewhere.Id);

        _policies.ResolveInheritedPolicyAboveAsync(first.Id, Arg.Any<CancellationToken>()).Returns(_otherPolicy, _policy);
        _policies.ResolveInheritedPolicyAboveAsync(elsewhere.Id, Arg.Any<CancellationToken>()).Returns(_policy);

        await CreateDirectoryService().MoveDirectoryAsync([first.Id, second.Id, elsewhere.Id], _destinationId,
            _userId, ct: Ct);

        await _policies.DidNotReceive().ResolveInheritedPolicyAboveAsync(second.Id, Arg.Any<CancellationToken>());
        await _backfillQueue.Received(1).EnqueuePolicyAsync(_policy, Arg.Any<DateTimeOffset>(),
            Arg.Is<IReadOnlyList<Guid>?>(ids => IsExactly(ids, first.Id, second.Id)),
            Arg.Any<IReadOnlyList<Guid>?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveDirectory_underTheSameInheritedPolicy_queuesNothing()
    {
        var moved = Guid.NewGuid();
        GivenMovableFolders(moved);
        GivenInheritedPolicy(moved, before: _policy, after: _policy);

        await CreateDirectoryService().MoveDirectoryAsync([moved], _destinationId, _userId, ct: Ct);

        await NothingQueued();
    }

    [Fact]
    public async Task MoveDirectory_folderWhoseOwnInheritedPolicyGovernsItsTree_queuesNothing()
    {
        var moved = Guid.NewGuid();
        GivenMovableFolders(moved);
        GivenInheritedPolicy(moved, before: null, after: _policy);

        _policies.GetWithRulesByDirectoryIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new DirectoryPolicy
            {
                DirectoryId = moved,
                InheritedByChildren = true,
                Rules = [new PolicyRule { Id = Guid.NewGuid() }],
            }]);

        await CreateDirectoryService().MoveDirectoryAsync([moved], _destinationId, _userId, ct: Ct);

        await NothingQueued();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task MoveDirectory_ownPolicyThatLeavesChildrenToTheParent_isStillSwept(bool inherited, bool withRule)
    {
        var moved = Guid.NewGuid();
        GivenMovableFolders(moved);
        GivenInheritedPolicy(moved, before: null, after: _policy);

        List<PolicyRule> rules = [];
        if (withRule) rules.Add(new PolicyRule { Id = Guid.NewGuid() });

        _policies.GetWithRulesByDirectoryIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new DirectoryPolicy { DirectoryId = moved, InheritedByChildren = inherited, Rules = rules }]);

        await CreateDirectoryService().MoveDirectoryAsync([moved], _destinationId, _userId, ct: Ct);

        await _backfillQueue.Received(1).EnqueuePolicyAsync(_policy, Arg.Any<DateTimeOffset>(),
            Arg.Is<IReadOnlyList<Guid>?>(ids => IsExactly(ids, moved)),
            Arg.Any<IReadOnlyList<Guid>?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveDirectory_subfolderChosenWithItsParent_isLeftToTheParentsSweep()
    {
        var moved = new Directory { Id = Guid.NewGuid(), Name = "album", OwnerId = _userId };
        var inside = new Directory { Id = Guid.NewGuid(), Name = "disc 1", OwnerId = _userId, ParentId = moved.Id };
        _directories.FindAsync(Arg.Any<Expression<Func<Directory, bool>>>(), Arg.Any<CancellationToken>())
            .Returns([inside, moved]);
        GivenTheMoveChanges(moved.Id);
        GivenInheritedPolicy(moved.Id, before: null, after: _policy);

        await CreateDirectoryService().MoveDirectoryAsync([inside.Id, moved.Id], _destinationId, _userId, ct: Ct);

        await _backfillQueue.Received(1).EnqueuePolicyAsync(_policy, Arg.Any<DateTimeOffset>(),
            Arg.Is<IReadOnlyList<Guid>?>(ids => IsExactly(ids, moved.Id)),
            Arg.Any<IReadOnlyList<Guid>?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveDirectory_noInheritedPolicyAtTheDestination_queuesNothing()
    {
        var moved = Guid.NewGuid();
        GivenMovableFolders(moved);
        GivenInheritedPolicy(moved, before: _otherPolicy, after: null);

        await CreateDirectoryService().MoveDirectoryAsync([moved], _destinationId, _userId, ct: Ct);

        await NothingQueued();
    }

    [Fact]
    public async Task MoveDirectory_toTheRoot_queuesNothing()
    {
        var moved = Guid.NewGuid();
        GivenTheMoveChanges(moved);

        await CreateDirectoryService().MoveDirectoryAsync([moved], null, _userId, ct: Ct);

        await _directories.DidNotReceiveWithAnyArgs().FindAsync(default!, default);
        await NothingQueued();
    }
}
