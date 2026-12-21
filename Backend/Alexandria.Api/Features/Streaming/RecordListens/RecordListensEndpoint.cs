using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Files.Streaming;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Streaming.RecordListens;

internal sealed class RecordListensRequest
{
    public List<FinishedListen> Listens { get; init; } = [];
}

internal sealed class RecordListensValidator : Validator<RecordListensRequest>
{
    // A client with more than this sends them in several requests.
    public const int MaxListens = 100;

    public RecordListensValidator()
    {
        RuleFor(x => x.Listens)
            .NotEmpty()
            .WithMessage("At least one listen must be given.")
            .Must(listens => listens is not null && listens.Count <= MaxListens)
            .WithMessage($"At most {MaxListens} listens can be recorded at once.");

        RuleForEach(x => x.Listens).ChildRules(listen =>
        {
            listen.RuleFor(l => l.Id).NotEmpty();
            listen.RuleFor(l => l.FileId).NotEmpty();
            listen.RuleFor(l => l.StartedAt).NotEmpty();
            listen.RuleFor(l => l.EndedAt).GreaterThanOrEqualTo(l => l.StartedAt);
            listen.RuleFor(l => l.StartPositionSeconds).GreaterThanOrEqualTo(0);
            listen.RuleFor(l => l.EndPositionSeconds).GreaterThanOrEqualTo(0);
            listen.RuleFor(l => l.ListenedSeconds).GreaterThanOrEqualTo(0);
        });
    }
}

/// <summary>
/// Takes listens that are already over, with the times they happened at. Success means the client
/// can forget all of them, including any that were skipped because their file is gone.
/// </summary>
internal sealed class RecordListensEndpoint(IStreamHistoryService historyService) : Endpoint<RecordListensRequest>
{
    public override void Configure()
    {
        Post("/stream-history/listens");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(RecordListensRequest req, CancellationToken ct)
    {
        await historyService.RecordListensAsync(req.Listens, User.GetUserId(), ct);

        await Send.NoContentAsync(ct);
    }
}
