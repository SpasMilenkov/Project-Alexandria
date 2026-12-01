using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Tags.UpdateTags;

public class UpdateTagEndpoint(IFileTagService tagService) : Endpoint<UpdateTagRequest, UpdateTagResponse>
{
    public override void Configure()
    {
        Patch("/tags/{TagId}");

        Summary(s =>
        {
            s.Summary = "Update a tag";
            s.Description = "Updates an existing tag's name. User must own the tag.";
            s.Responses[200] = "Tag updated successfully";
            s.Responses[400] = "Bad request - invalid data";
            s.Responses[404] = "Tag not found or not the owner";
            s.Responses[409] = "A tag with this name already exists";
        });
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(UpdateTagRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        var tag = await tagService.UpdateTagAsync(req.TagId,
            userId,
            name: req.Name,
            color: req.Color,
            icon: req.Icon,
            description: req.Description,
            ct);

        await Send.OkAsync(new UpdateTagResponse
        {
            Id = tag.Id,
            Name = tag.Name,
            UpdatedAt = tag.UpdatedAt ?? DateTime.UtcNow
        }, ct);
    }
}