using System.Linq.Expressions;
using Alexandria.Common;
using Alexandria.Common.Audit;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Dto.Directories;
using Alexandria.Dto.Files;
using Alexandria.Dto.Policies;
using Alexandria.Services.Storage.Directories;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Directory = Alexandria.Data.Models.Directory;

namespace Alexandria.Tests.Unit.Policies;

public class CopyBackfillTriggerTests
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

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public CopyBackfillTriggerTests()
    {
        _unitOfWork.Files.Returns(_files);
        _unitOfWork.Directories.Returns(_directories);
        _unitOfWork.DirectoryPolicies.Returns(_policies);

        _directoryLookup.DirectoryExistsWithOwnershipAsync(_destinationId, _userId, Arg.Any<CancellationToken>())
            .Returns(true);
        _directories.ExistsAsync(Arg.Any<Expression<Func<Directory, bool>>>(), Arg.Any<CancellationToken>())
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

    private void GivenDestinationPolicy(DirectoryPolicyDto? policy) =>
        _policies.ResolveEffectivePolicyAsync(_destinationId, Arg.Any<CancellationToken>()).Returns(policy);

    private Task NothingQueued()
        => _backfillQueue.DidNotReceiveWithAnyArgs().EnqueuePolicyAsync(default!, default, default, default, default);

    [Fact]
    public async Task CopyFiles_intoAFolderWithAPolicy_sweepsOnlyTheCopiesBeforeCommit()
    {
        var copies = new[] { Guid.NewGuid(), Guid.NewGuid() };
        _files.CopyFilesAsync(Arg.Any<Guid[]>(), _destinationId, _userId, Arg.Any<CancellationToken>())
            .Returns(new CopiedFiles { Ids = copies, Renamed = [] });
        GivenDestinationPolicy(_policy);

        await CreateFileService().CopyFilesAsync([Guid.NewGuid(), Guid.NewGuid()], _destinationId, _userId, Ct);

        Received.InOrder(() =>
        {
            _backfillQueue.EnqueuePolicyAsync(_policy, Arg.Any<DateTimeOffset>(),
                Arg.Is<IReadOnlyList<Guid>?>(x => x == null),
                Arg.Is<IReadOnlyList<Guid>?>(ids => ids != null && ids.SequenceEqual(copies)),
                Arg.Any<CancellationToken>());
            _unitOfWork.CommitAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task CopyFiles_intoAFolderWithoutAPolicy_queuesNothing()
    {
        _files.CopyFilesAsync(Arg.Any<Guid[]>(), _destinationId, _userId, Arg.Any<CancellationToken>())
            .Returns(new CopiedFiles { Ids = [Guid.NewGuid()], Renamed = [] });
        GivenDestinationPolicy(null);

        await CreateFileService().CopyFilesAsync([Guid.NewGuid()], _destinationId, _userId, Ct);

        await NothingQueued();
    }

    [Fact]
    public async Task CopyFiles_toTheRoot_queuesNothing()
    {
        _files.CopyFilesAsync(Arg.Any<Guid[]>(), null, _userId, Arg.Any<CancellationToken>())
            .Returns(new CopiedFiles { Ids = [Guid.NewGuid()], Renamed = [] });

        await CreateFileService().CopyFilesAsync([Guid.NewGuid()], null, _userId, Ct);

        await NothingQueued();
    }

    [Fact]
    public async Task CopyDirectory_intoAFolderWithAPolicy_sweepsTheCopiedTreeBeforeCommit()
    {
        var copiedFolder = Guid.NewGuid();
        _directories.CopyDirectoryAsync(Arg.Any<Guid>(), _destinationId, _userId, Arg.Any<CancellationToken>())
            .Returns(new CopiedDirectory { DirectoryId = copiedFolder, FileIds = [Guid.NewGuid()], Renamed = [] });
        GivenDestinationPolicy(_policy);

        await CreateDirectoryService().CopyDirectoryAsync(Guid.NewGuid(), _destinationId, _userId, Ct);

        Received.InOrder(() =>
        {
            _backfillQueue.EnqueuePolicyAsync(_policy, Arg.Any<DateTimeOffset>(),
                Arg.Is<IReadOnlyList<Guid>?>(ids => ids != null && ids.SequenceEqual(new[] { copiedFolder })),
                Arg.Is<IReadOnlyList<Guid>?>(x => x == null), Arg.Any<CancellationToken>());
            _unitOfWork.CommitAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task CopyDirectory_toTheRoot_queuesNothing()
    {
        _directories.CopyDirectoryAsync(Arg.Any<Guid>(), null, _userId, Arg.Any<CancellationToken>())
            .Returns(new CopiedDirectory { DirectoryId = Guid.NewGuid(), FileIds = [], Renamed = [] });

        await CreateDirectoryService().CopyDirectoryAsync(Guid.NewGuid(), null, _userId, Ct);

        await NothingQueued();
    }
}