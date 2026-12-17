using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Api.Features.Streaming.Playlists.GetPlaylist;
using Alexandria.Common.Playlists;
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
    public Guid[] FileIds { get; init; } = [];
    public Guid[] DirectoryIds { get; init; } = [];
}

internal sealed class CreatePlaylistRequestValidator : Validator<CreatePlaylistRequest>
{
    public CreatePlaylistRequestValidator()
    {
        RuleFor(x => x.FileIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids.Length <= PlaylistLimits.MaxSongsPerRequest)
            .WithMessage($"You can add up to {PlaylistLimits.MaxSongsPerRequest} files at a time.");

        RuleFor(x => x.DirectoryIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids.Length <= PlaylistLimits.MaxSongsPerRequest)
            .WithMessage($"You can add up to {PlaylistLimits.MaxSongsPerRequest} folders at a time.");

        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(256);

        RuleFor(x => x.Description)
            .MaximumLength(1024)
            .When(x => x.Description is not null);
    }
}

internal sealed class CreatePlaylistEndpoint(IPlaylistService playlistService)
    : Endpoint<CreatePlaylistRequest, CreatedPlaylistDto>
{
    public override void Configure()
    {
        Post("/playlists");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(CreatePlaylistRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        var selection = new PlaylistSongSelection
        {
            FileIds = req.FileIds,
            DirectoryIds = req.DirectoryIds,
        };

        var result = await playlistService.CreateAsync(
            req.Name,
            req.Description,
            req.AmbientTheme,
            req.HasCover,
            userId,
            selection,
            ct);

        await Send.CreatedAtAsync<GetPlaylistEndpoint>(
            new { Id = result.Playlist.Id }, result, cancellation: ct);
    }
}
