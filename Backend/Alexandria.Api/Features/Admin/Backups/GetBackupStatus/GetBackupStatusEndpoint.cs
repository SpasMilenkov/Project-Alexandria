using Alexandria.Common.Services;
using Alexandria.Dto.Backups;
using FastEndpoints;
using Microsoft.AspNetCore.Mvc;

namespace Alexandria.Api.Features.Admin.Backups.GetBackupStatus;

/// <summary>
/// Read-only: backups are started and changed in the Builder, so the API never needs control over
/// Docker or the backup keys.
/// </summary>
sealed class GetBackupStatusEndpoint(IBackupStatusService backups) : EndpointWithoutRequest<BackupStatusDto>
{
    public override void Configure()
    {
        Get("/admin/backups");
        Policies(Common.Auth.Policies.RequireAdmin);
        ResponseCache(0, ResponseCacheLocation.None, noStore: true);
    }

    public override async Task HandleAsync(CancellationToken ct) => await Send.OkAsync(await backups.GetAsync(ct), ct);
}
