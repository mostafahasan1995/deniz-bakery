using System.Net;
using Gym.Contracts;

namespace Gym.Client.Sample;

/// <summary>The one-press update in the sample: nothing waits until <see cref="SimulateUpdate"/> says so.</summary>
public sealed partial class SampleGymApi
{
    private UpdateSettingsDto updateSettings = new(new TimeOnly(7, 0), new TimeOnly(8, 0));
    private string? availableUpdate;
    private bool updateInstalling;
    private bool updateApproved = true;
    private string? updateCheckError;
    private UpdateDownloadDto? updateDownload;
    private bool updateUnfinished;

    /// <summary>Smoke screenshots: this release waits on the server (null: none); how the last look ended; whether the owner's switch is on.</summary>
    public void SimulateUpdate(string? version, string? checkError = null, bool approved = true)
    {
        availableUpdate = version;
        updateCheckError = checkError;
        updateApproved = approved;
        updateInstalling = false;
        updateDownload = null;
        updateUnfinished = false;
    }

    /// <summary>Smoke screenshots: the server downloads 0.9.0 now.</summary>
    public void SimulateDownload(long received, long total)
    {
        SimulateUpdate(null);
        updateDownload = new UpdateDownloadDto("0.9.0", received, total);
    }

    /// <summary>Smoke screenshots: the download of 0.9.0 stopped; the next look is tomorrow at 07:00.</summary>
    public void SimulateUnfinishedDownload()
    {
        SimulateUpdate(null, "update_no_connection");
        updateUnfinished = true;
    }

    public Task<UpdateStatusDto> GetUpdateStatusAsync(CancellationToken ct = default)
    {
        var checkedAt = DateTime.Today.AddHours(7).AddMinutes(1).ToUniversalTime();
        var last = new UpdateResultDto("0.7.0", "0.8.0", UpdateOutcomeKind.Succeeded, DateTime.Today.AddDays(-9).AddHours(9).AddMinutes(12).ToUniversalTime(), null, null);
        return Task.FromResult(new UpdateStatusDto(
            "0.8.0", updateApproved ? availableUpdate : null, true, updateDownload is not null, updateInstalling, checkedAt,
            updateCheckError is null ? checkedAt : checkedAt.AddDays(-1), updateCheckError, last, updateApproved ? null : availableUpdate,
            updateDownload, updateUnfinished ? "0.9.0" : null, DateTime.Today.AddDays(1).AddHours(7).ToUniversalTime()));
    }

    public Task<UpdateStatusDto> CheckForUpdateAsync(CancellationToken ct = default) => GetUpdateStatusAsync(ct);

    public Task<UpdateStatusDto> StartUpdateAsync(StartUpdateRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (availableUpdate is null || request.Version != availableUpdate)
        {
            throw new GymApiException(HttpStatusCode.Conflict, "update_changed", "Another release waits now.");
        }

        if (!updateApproved)
        {
            throw new GymApiException(HttpStatusCode.Conflict, "update_not_approved", "The release is not approved any more.");
        }

        updateInstalling = true;
        return GetUpdateStatusAsync(ct);
    }

    public Task<UpdateSettingsDto> GetUpdateSettingsAsync(CancellationToken ct = default) => Task.FromResult(updateSettings);

    public Task<UpdateSettingsDto> SaveUpdateSettingsAsync(SaveUpdateSettingsRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        updateSettings = new UpdateSettingsDto(request.Time, request.SecondTime ?? updateSettings.SecondTime);
        return Task.FromResult(updateSettings);
    }
}
