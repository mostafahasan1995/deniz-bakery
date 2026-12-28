using System.Net;
using Gym.Contracts;

namespace Gym.Client.Sample;

/// <summary>The one-press update in the sample: nothing waits until <see cref="SimulateUpdate"/> says so.</summary>
public sealed partial class SampleGymApi
{
    private const string SampleUpdateAddress = "https://updates.example.com/titanfit/";

    private UpdateSettingsDto updateSettings = new(new TimeOnly(6, 0), [SampleUpdateAddress], [SampleUpdateAddress]);
    private string? availableUpdate;
    private bool updateInstalling;

    /// <summary>Smoke screenshots: this release waits on the server (null: none).</summary>
    public void SimulateUpdate(string? version)
    {
        availableUpdate = version;
        updateInstalling = false;
    }

    public Task<UpdateStatusDto> GetUpdateStatusAsync(CancellationToken ct = default)
    {
        var checkedAt = DateTime.Today.AddHours(6).AddMinutes(1).ToUniversalTime();
        var last = new UpdateResultDto("0.7.0", "0.8.0", UpdateOutcomeKind.Succeeded, DateTime.Today.AddDays(-9).AddHours(9).AddMinutes(12).ToUniversalTime(), null, null);
        return Task.FromResult(new UpdateStatusDto("0.8.0", availableUpdate, true, false, updateInstalling, checkedAt, checkedAt, null, last));
    }

    public Task<UpdateStatusDto> CheckForUpdateAsync(CancellationToken ct = default) => GetUpdateStatusAsync(ct);

    public Task<UpdateStatusDto> StartUpdateAsync(StartUpdateRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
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
        updateSettings = updateSettings with { Time = request.Time, Addresses = request.Addresses.Count > 0 ? request.Addresses : updateSettings.DefaultAddresses };
        return Task.FromResult(updateSettings);
    }
}
