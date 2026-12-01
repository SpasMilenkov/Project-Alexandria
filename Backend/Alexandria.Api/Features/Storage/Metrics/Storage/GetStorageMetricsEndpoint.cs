using Alexandria.Dto.Metrics;
using Alexandria.Services.Storage;
using FastEndpoints;

namespace Alexandria.Api.Features.Storage.Metrics.Storage;

public class GetStorageMetricsEndpoint(MetricsService metricsService) : EndpointWithoutRequest<StorageInfo>
{
    public override void Configure()
    {
        Get("/storage/available");
        Summary(s =>
        {
            s.Summary = "Get available storage from Garage";
            s.Description = "Returns storage metrics from Garage HQ";
            s.Response<StorageInfo>(200, "Storage information retrieved successfully");
            s.Response(500, "Internal server error");
        });
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var storageInfo = await metricsService.GetStorageInfoAsync();
        await Send.OkAsync(storageInfo, ct);
    }
}