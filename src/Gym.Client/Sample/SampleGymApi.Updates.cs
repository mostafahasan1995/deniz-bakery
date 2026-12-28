using System.Net;
using Gym.Contracts;

namespace Gym.Client.Sample;

/// <summary>The one-press update in the sample: nothing waits until <see cref="SimulateUpdate"/> says so.</summary>
public sealed partial class SampleGymApi
{
    private const string SampleUpdateAddress = "https://updates.example.com/titanfit/";

    private UpdateSettingsDto updateSettings = new(new TimeOnly(7, 0), [SampleUpdateAddress], [SampleUpdateAddress], new TimeOnly(0, 0), new TimeOnly(7, 0), new TimeOnly(8, 0));
    private string? availableUpdate;
    private bool updateInstalling;
    private bool outsideUpdateHours;
    private string? updateCheckError;
    private bool updateApproved = true;

    /// <summary>
    /// Smoke screenshots: this release waits on the server (null: none), in the hours of the button (they change in a
    /// minute) or outside them; how the last look ended; and whether the owner's switch is on.
    /// </summary>
    public void SimulateUpdate(string? version, bool outsideHours = false, string? checkError = null, bool approved = true)
    {
        availableUpdate = version;
        updateInstalling = false;
        outsideUpdateHours = outsideHours;
        updateCheckError = checkError;
        updateApproved = approved;
    }

    public Task<UpdateStatusDto> GetUpdateStatusAsync(CancellationToken ct = default)
    {
        var checkedAt = DateTime.Today.AddHours(7).AddMinutes(1).ToUniversalTime();
        var last = new UpdateResultDto("0.7.0", "0.8.0", UpdateOutcomeKind.Succeeded, DateTime.Today.AddDays(-9).AddHours(9).AddMinutes(12).ToUniversalTime(), null, null);
        return Task.FromResult(new UpdateStatusDto(
            "0.8.0", updateApproved ? availableUpdate : null, true, false, updateInstalling, checkedAt, updateCheckError is null ? checkedAt : checkedAt.AddDays(-1), updateCheckError, last,
            outsideUpdateHours, 60, updateApproved ? null : availableUpdate));
    }

    public Task<UpdateStatusDto> CheckForUpdateAsync(CancellationToken ct = default) => GetUpdateStatusAsync(ct);

    public Task<UpdateStatusDto> StartUpdateAsync(StartUpdateRequest request, CancellationToken ct = default) => outsideUpdateHours
        ? throw new GymApiException(HttpStatusCode.Conflict, "update_outside_hours", "The update button does not work at this hour.")
        : StartUpdateAtAnyHourAsync(request, ct);

    public Task<UpdateStatusDto> StartUpdateAtAnyHourAsync(StartUpdateRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (availableUpdate is not null && !updateApproved)
        {
            throw new GymApiException(HttpStatusCode.Conflict, "update_not_approved", "The release is not approved any more.");
        }

        if (availableUpdate is null || request.Version != availableUpdate)
        {
            throw new GymApiException(HttpStatusCode.Conflict, "update_changed", "Another release waits now.");
        }

        updateInstalling = true;
        return GetUpdateStatusAsync(ct);
    }

    public Task<UpdateSettingsDto> GetUpdateSettingsAsync(CancellationToken ct = default) => Task.FromResult(updateSettings);

    public Task<UpdateSettingsDto> SaveUpdateSettingsAsync(SaveUpdateSettingsRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        updateSettings = updateSettings with
        {
            Time = request.Time,
            Addresses = request.Addresses.Count > 0 ? request.Addresses : updateSettings.DefaultAddresses,
            SecondTime = request.SecondTime ?? updateSettings.SecondTime,
            ButtonFrom = request.ButtonFrom ?? updateSettings.ButtonFrom,
            ButtonUntil = request.ButtonUntil ?? updateSettings.ButtonUntil,
        };
        return Task.FromResult(updateSettings);
    }
}
