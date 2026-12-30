using System.Linq.Expressions;
using Alexandria.Common;
using Alexandria.Common.Audit;
using Alexandria.Common.Config;
using Alexandria.Common.Queues;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Services.Storage.Content;
using Alexandria.Services.Storage.Content.Mime;
using Amazon.S3;
using Amazon.S3.Model;
using AwesomeAssertions;
using Blake3;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Unit.ContentStorage;

public class KeepBothUploadTests
{
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IFileRepository _files = Substitute.For<IFileRepository>();
    private readonly IFileVersionRepository _versions = Substitute.For<IFileVersionRepository>();
    private readonly IUploadRepository _uploads = Substitute.For<IUploadRepository>();
    private readonly ITransactionLocks _locks = Substitute.For<ITransactionLocks>();
    private readonly IAmazonS3 _s3 = Substitute.For<IAmazonS3>();
    private readonly ContentStorageService _sut;
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _folderId = Guid.NewGuid();
    private readonly byte[] _bytes = "attachment"u8.ToArray();
    private readonly List<File> _createdFiles = [];

    public KeepBothUploadTests()
    {
        _unitOfWork.Files.Returns(_files);
        _unitOfWork.FileVersions.Returns(_versions);
        _unitOfWork.ContentObjects.Returns(Substitute.For<IContentObjectRepository>());
        _unitOfWork.Uploads.Returns(_uploads);
        _unitOfWork.Locks.Returns(_locks);

        var config = Substitute.For<IOptions<S3Config>>();
        config.Value.Returns(new S3Config());

        var fileService = Substitute.For<IFileService>();
        fileService.FolderWithOwnershipExistsAsync(Arg.Any<Guid?>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        _files.FirstOrDefaultAsync(Arg.Any<Expression<Func<File, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(call => _createdFiles.FirstOrDefault(call.Arg<Expression<Func<File, bool>>>().Compile()));

        _files.CreateAsync(Arg.Do<File>(_createdFiles.Add), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<File>());

        _versions.AddAsync(Arg.Any<FileVersion>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var version = call.Arg<FileVersion>();
                version.Id = Guid.NewGuid();
                return version;
            });

        _sut = new ContentStorageService(
            _s3,
            Substitute.For<IAmazonS3>(),
            _unitOfWork,
            config,
            Substitute.For<ILogger<ContentStorageService>>(),
            Substitute.For<IPromotionQueue>(),
            fileService,
            new AuditContext(),
            Substitute.For<IUserSettingsService>(),
            Substitute.For<IPublisherService>(),
            new MimeTypeResolver(Substitute.For<IMimeSniffer>()));
    }

    private Guid GivenUpload()
    {
        using var hasher = Hasher.New();
        hasher.Update(_bytes);

        var upload = new Upload
        {
            Id = Guid.NewGuid(),
            Status = UploadStatus.InProgress,
            Hash = hasher.Finalize().AsSpan().ToArray(),
            TempObjectKey = Guid.NewGuid().ToString(),
            Size = _bytes.Length,
            MimeType = "image/png",
            UserId = _userId
        };

        _uploads.FirstOrDefaultAsync(Arg.Any<Expression<Func<Upload, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(upload);
        _uploads.TryClaimForFinalizeAsync(upload.Id, _userId, Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(true);

        _s3.GetObjectAsync(Arg.Any<GetObjectRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => new GetObjectResponse
            {
                ResponseStream = new MemoryStream(_bytes),
                ContentLength = _bytes.Length
            });

        return upload.Id;
    }

    private void GivenTakenNames(params string[] names)
    {
        _files.GetNamesStartingWithAsync(_folderId, _userId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => names
                .Where(n => n.StartsWith(call.ArgAt<string>(2), StringComparison.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private Task<UploadResult> Finalize(Guid uploadId, string fileName, NameTakenAction ifNameTaken) =>
        _sut.FinalizeFileUpload(fileName, uploadId, _userId, null, null, null, null, null, null, null,
            directoryId: _folderId, ifNameTaken: ifNameTaken, ct: TestContext.Current.CancellationToken);

    [Fact]
    public async Task KeepBoth_takenName_savesANewFileUnderTheNextFreeName()
    {
        var existing = new File
        {
            Id = Guid.NewGuid(),
            Name = "image.png",
            MimeType = "image/png",
            DirectoryId = _folderId,
            OwnerId = _userId,
        };
        _createdFiles.Add(existing);
        GivenTakenNames("image.png", "Image 2.png");

        var result = await Finalize(GivenUpload(), "image.png", NameTakenAction.KeepBoth);

        result.IsNewVersion.Should().BeFalse();
        result.ObjectName.Should().Be("image 3.png");
        result.FileId.Should().NotBe(existing.Id);
        _createdFiles.Should().Contain(f => f.Id == result.FileId && f.Name == "image 3.png");
    }

    [Fact]
    public async Task KeepBoth_locksTheFolderBeforeReadingItsNames()
    {
        GivenTakenNames();

        await Finalize(GivenUpload(), "image.png", NameTakenAction.KeepBoth);

        Received.InOrder(() =>
        {
            _locks.LockFileNamesAsync(_folderId, _userId, Arg.Any<CancellationToken>());
            _files.GetNamesStartingWithAsync(_folderId, _userId, "image", Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task KeepBoth_freeName_keepsIt()
    {
        GivenTakenNames("image-old.png");

        var result = await Finalize(GivenUpload(), "image.png", NameTakenAction.KeepBoth);

        result.ObjectName.Should().Be("image.png");
    }

    [Fact]
    public async Task KeepBoth_takenNameAtTheLengthLimit_shortensTheStemToFitTheCounter()
    {
        var longName = new string('a', 251) + ".png";
        var shortened = new string('a', 247) + ".png";
        GivenTakenNames(longName, shortened);

        var result = await Finalize(GivenUpload(), longName, NameTakenAction.KeepBoth);

        result.ObjectName.Should().Be(new string('a', 247) + " 2.png");
        result.ObjectName.Length.Should().BeLessThanOrEqualTo(255);
    }

    [Fact]
    public async Task NewVersion_takenName_addsAVersionWithoutTakingTheLock()
    {
        var existing = new File
        {
            Id = Guid.NewGuid(),
            Name = "image.png",
            MimeType = "image/png",
            DirectoryId = _folderId,
            OwnerId = _userId,
            CurrentVersionId = Guid.NewGuid(),
        };
        _createdFiles.Add(existing);

        _versions.GetByIdAsync(existing.CurrentVersionId.Value, Arg.Any<CancellationToken>())
            .Returns(new FileVersion
            {
                Id = existing.CurrentVersionId.Value,
                VersionNumber = 1,
                MimeType = "image/png",
                Size = 3,
            });

        var result = await Finalize(GivenUpload(), "image.png", NameTakenAction.NewVersion);

        result.IsNewVersion.Should().BeTrue();
        result.FileId.Should().Be(existing.Id);
        await _locks.DidNotReceive().LockFileNamesAsync(Arg.Any<Guid?>(), Arg.Any<Guid>(),
            Arg.Any<CancellationToken>());
    }
}
