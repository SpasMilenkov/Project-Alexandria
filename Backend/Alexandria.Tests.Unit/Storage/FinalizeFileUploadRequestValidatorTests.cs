using Alexandria.Api.Features.Storage.Files.FinalizeFileUpload;
using Alexandria.Data.Models.Enumerators;
using AwesomeAssertions;
using FluentValidation.Results;

namespace Alexandria.Tests.Unit.Storage;

public class FinalizeFileUploadRequestValidatorTests
{
    private static FinalizeFileUploadRequest EncryptedRequest() => new()
    {
        UploadId = Guid.NewGuid(),
        FileName = "secret.bin",
        IsEncrypted = true,
        EncryptionIv = new byte[12],
        EncryptionSalt = new byte[16],
        IntegrityTag = new byte[16],
        KdfVersion = KeyDerivation.Argon2id,
        IterationCount = 3,
        KdfMemoryKiB = 65_536,
    };

    private static ValidationResult Validate(FinalizeFileUploadRequest request) =>
        new FinalizeFileUploadRequestValidator().Validate(request);

    [Fact]
    public void Validate_standardArgon2idPreset_isValid()
    {
        Validate(EncryptedRequest()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_lightArgon2idPreset_isValid()
    {
        var request = EncryptedRequest();
        request.IterationCount = 2;
        request.KdfMemoryKiB = 19_456;

        Validate(request).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData((short)1)]
    public void Validate_encryptedWithoutArgon2id_isRejected(short? kdfVersion)
    {
        var request = EncryptedRequest();
        request.KdfVersion = (KeyDerivation?)kdfVersion;

        Validate(request).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(800_000)]
    public void Validate_passesOutsideTheArgon2idRange_areRejected(int? iterations)
    {
        var request = EncryptedRequest();
        request.IterationCount = iterations;

        Validate(request).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(19_455)]
    [InlineData(262_145)]
    public void Validate_memoryOutsideTheArgon2idRange_isRejected(int? memoryKiB)
    {
        var request = EncryptedRequest();
        request.KdfMemoryKiB = memoryKiB;

        Validate(request).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_unencryptedUpload_needsNoKeyDerivation()
    {
        var request = new FinalizeFileUploadRequest
        {
            UploadId = Guid.NewGuid(),
            FileName = "plain.txt",
            IsEncrypted = false,
        };

        Validate(request).IsValid.Should().BeTrue();
    }
}
