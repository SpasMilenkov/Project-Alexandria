using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Api.Features.Streaming.Playlists.GetPlaylist;
using Alexandria.Common.Services;
using Alexandria.Dto.Files.Streaming.Playlist;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Streaming.Playlists.CreatePlaylist;

internal sealed class CreatePlaylistRequest
{
    public string Name { get; init; } = null!;
    public string? Description { get; init; }
    public string? AmbientTheme { get; init; }
    public bool HasCover { get; init; } = false;
    public Guid[] InitialTranspilationJobIds { get; init; } = [];
}

internal sealed class CreatePlaylistRequestValidator : Validator<CreatePlaylistRequest>
{
    // Every id becomes an ownership lookup and an inserted row, so this should be kept bounded.
    public const int MaxInitialJobs = 500;

    public CreatePlaylistRequestValidator()
    {
        RuleFor(x => x.InitialTranspilationJobIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids.Length <= MaxInitialJobs)
            .WithMessage($"A new playlist can start with at most {MaxInitialJobs} tracks.");

        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(256);

        RuleFor(x => x.Description)
            .MaximumLength(1024)
            .When(x => x.Description is not null);
    }
}

internal sealed class CreatePlaylistEndpoint(IPlaylistService playlistService)
    : Endpoint<CreatePlaylistRequest, PlaylistDto>
{
    public override void Configure()
    {
        Post("/playlists");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(CreatePlaylistRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        var result = await playlistService.CreateAsync(
            req.Name,
            req.Description,
            req.AmbientTheme,
            req.HasCover,
            req.InitialTranspilationJobIds,
            userId,
            ct);

        await Send.CreatedAtAsync<GetPlaylistEndpoint>(
            new { Id = result.Id }, result, cancellation: ct);
    }
}