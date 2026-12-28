using System.Security.Claims;
using Gym.Api.Auth;
using Gym.Api.Updates;

namespace Gym.Api.Endpoints;

internal static class UpdateEndpoints
{
    /// <summary>
    /// The one-press update (docs/PLAN.md "One-press update"): the status, "Check now" and the button for the permission
    /// system.update, the settings for the permission settings, and the station setup for the gym's PCs without a login
    /// (the same public file as on the release page; the station checks its signature).
    /// </summary>
    public static void MapUpdateEndpoints(this RouteGroupBuilder api)
    {
        var updates = api.MapGroup("/updates").WithTags("Updates").RequireAuthorization(Policies.AnyStaff);

        updates.MapGet("/status", (UpdateCenter center) => center.GetStatus()).RequirePermission(PermissionNames.SystemUpdate, PermissionNames.Settings);

        // Answers at once; the status says when it is over. Not tied to the request.
        updates.MapPost("/check", (UpdateCenter center, ILogger<UpdateCenter> logger) =>
        {
            var check = center.CheckAsync(CancellationToken.None);
            _ = check.ContinueWith(
                failed => logger.LogError(failed.Exception, "Looking for an update failed."),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            return center.GetStatus();
        }).RequirePermission(PermissionNames.SystemUpdate, PermissionNames.Settings);

        // 409 update_changed (another release waits, or none), update_running, update_not_approved (the owner's switch is off again).
        updates.MapPost("/start", (StartUpdateRequest request, ClaimsPrincipal user, UpdateCenter center) => center.Start(request, user.StaffId()))
            .RequirePermission(PermissionNames.SystemUpdate);

        updates.MapGet("/settings", (UpdateCenter center) => center.GetSettings()).RequirePermission(PermissionNames.Settings);
        updates.MapPut("/settings", (SaveUpdateSettingsRequest request, UpdateCenter center) => center.SaveSettings(request))
            .RequirePermission(PermissionNames.Settings);

        api.MapGet("/updates/station/{name}", (string name, UpdateCenter center) => center.FindStationFile(name) is { } file
            ? Results.File(file, "application/octet-stream", enableRangeProcessing: true)
            : Results.NotFound()).WithTags("Updates").AllowAnonymous();
    }
}
