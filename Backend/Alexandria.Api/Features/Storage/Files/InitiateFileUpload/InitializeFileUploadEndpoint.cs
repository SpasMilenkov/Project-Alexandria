using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Storage.Files.InitiateFileUpload;

internal sealed class InitializeFileUploadRequest
{
    public required string ContentType { get; set; }
    public required string Hash { get; set; }
    public required long ContentLength { get; set; }
    public Guid? DirectoryId { get; set; }

    /// <summary>
    /// Only read by the batch endpoint, which then leaves out a file its folder already has with the
    /// same content, or as an encrypted file.
    /// </summary>
    public string? FileName { get; set; }
}

internal sealed class InitializeFileUploadResponse
{
    public Guid UploadId { get; set; }
    public required string UploadUrl { get; set; }
}

sealed class InitializeFileUploadRequestValidator : Validator<InitializeFileUploadRequest>
{
    public InitializeFileUploadRequestValidator()
    {
        RuleFor(x => x.ContentType)
            .NotEmpty()
            .MaximumLength(100)
            .WithMessage("Content type is required.");

        RuleFor(x => x.Hash)
            .NotEmpty()
            .Length(64)
            .Matches("^[a-fA-F0-9]+$")
            .WithMessage("Hash must be a valid 64-character hexadecimal string.");


        RuleFor(x => x.DirectoryId)
            .NotEqual(Guid.Empty)
            .When(x => x.DirectoryId.HasValue)
            .WithMessage("DirectoryId cannot be an empty GUID.");

        // Archives can carry such a name. Postgres refuses it, which would fail the whole batch.
        RuleFor(x => x.FileName)
            .Must(name => name is null || !name.Contains('\0'))
            .WithMessage("The file name contains a character that can't be used.");
    }
}

sealed class InitializeFileUploadEndpoint(IContentStorageService s3Service)
    : Endpoint<InitializeFileUploadRequest, InitializeFileUploadResponse>
{
    public override void Configure()
    {
        Post("files/init-upload");
        Policies(Common.Auth.Policies.CanUpload);
    }

    public override async Task HandleAsync(InitializeFileUploadRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        var result = await s3Service.InitiateFileUpload(
            req.ContentType,
            req.Hash,
            userId,
            req.ContentLength,
            req.DirectoryId, ct);

        await Send.OkAsync(
            new InitializeFileUploadResponse
            {
                UploadId = result.Item1,
                UploadUrl = result.Item2
            },
            ct
        );
    }
}