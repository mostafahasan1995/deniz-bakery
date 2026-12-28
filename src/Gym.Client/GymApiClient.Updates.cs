using Gym.Contracts;

namespace Gym.Client;

public sealed partial class GymApiClient
{
    public Task<UpdateStatusDto> GetUpdateStatusAsync(CancellationToken ct = default) => GetAsync<UpdateStatusDto>("api/updates/status", ct);

    public Task<UpdateStatusDto> CheckForUpdateAsync(CancellationToken ct = default) => PostAsync<UpdateStatusDto>("api/updates/check", null, ct);

    public Task<UpdateStatusDto> StartUpdateAsync(StartUpdateRequest request, CancellationToken ct = default) =>
        PostAsync<UpdateStatusDto>("api/updates/start", request, ct);

    public Task<UpdateStatusDto> StartUpdateAtAnyHourAsync(StartUpdateRequest request, CancellationToken ct = default) =>
        PostAsync<UpdateStatusDto>("api/updates/start-at-any-hour", request, ct);

    public Task<UpdateSettingsDto> GetUpdateSettingsAsync(CancellationToken ct = default) => GetAsync<UpdateSettingsDto>("api/updates/settings", ct);

    public Task<UpdateSettingsDto> SaveUpdateSettingsAsync(SaveUpdateSettingsRequest request, CancellationToken ct = default) =>
        SendAsync<UpdateSettingsDto>(HttpMethod.Put, "api/updates/settings", request, ct);
}
