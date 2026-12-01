using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Exceptions.Home;
using Alexandria.Common.Services;
using Alexandria.Common.Widgets;
using Alexandria.Dto.Home;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Home.SaveWidgets;

public sealed class SaveWidgetsValidator : Validator<HomeBoardChanges>
{
    public SaveWidgetsValidator()
    {
        RuleFor(value => value).Custom((value, context) =>
        {
            try
            {
                HomeWidgetBatchValidation.ValidateRequest(value);
            }
            catch (HomeWidgetValidationException error)
            {
                foreach (var result in error.Results)
                {
                    foreach (var member in result.MemberNames)
                        context.AddFailure(member, result.ErrorMessage!);
                }
            }
        });
    }
}

public sealed class SaveWidgetsEndpoint(IHomeWidgetService service) : Endpoint<HomeBoardChanges, HomeBoardDto>
{
    public override void Configure()
    {
        Patch("/home/widgets");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(HomeBoardChanges req, CancellationToken ct)
    {
        await Send.OkAsync(await service.SaveAsync(User.GetUserId(), req, ct), ct);
    }
}