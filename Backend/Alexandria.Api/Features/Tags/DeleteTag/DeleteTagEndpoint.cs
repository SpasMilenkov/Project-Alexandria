using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Tags.DeleteTag;

public class DeleteTagEndpoint(IFileTagService tagService) : Endpoint<DeleteTagRequest>
{
    public override void Configure()
    {
        Delete("/tags/{TagId}");

        Summary(s =>
        {
            s.Summary = "Delete a tag";
            s.Description = "Soft-deletes a tag. User must own the tag.";
            s.Responses[204] = "Tag deleted successfully";
            s.Responses[404] = "Tag not found or not the owner";
        });
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(DeleteTagRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        await tagService.DeleteTagAsync(req.TagId, userId, ct);
        await Send.NoContentAsync(ct);
    }
}