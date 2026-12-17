using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Playlists;
using Alexandria.Common.Services;
using Alexandria.Dto.Files.Streaming.Playlist;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Streaming.Playlists.AddPlaylistSongs;

internal sealed class AddPlaylistSongsRequest
{
    public Guid PlaylistId { get; init; }
    public Guid[] FileIds { get; init; } = [];
    public Guid[] DirectoryIds { get; init; } = [];
}

internal sealed class AddPlaylistSongsRequestValidator : Validator<AddPlaylistSongsRequest>
{
    public AddPlaylistSongsRequestValidator()
    {
        RuleFor(x => x.PlaylistId).NotEmpty();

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
    }
}

internal sealed class AddPlaylistSongsEndpoint(IPlaylistService playlistService)
    : Endpoint<AddPlaylistSongsRequest, AddPlaylistSongsResult>
{
    public override void Configure()
    {
        Post("/playlists/{playlistId}/songs");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(AddPlaylistSongsRequest req, CancellationToken ct)
    {
        var selection = new PlaylistSongSelection
        {
            FileIds = req.FileIds,
            DirectoryIds = req.DirectoryIds,
        };

        var result = await playlistService.AddSongsAsync(req.PlaylistId, selection, User.GetUserId(), ct);

        await Send.OkAsync(result, ct);
    }
}
