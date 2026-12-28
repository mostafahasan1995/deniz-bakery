namespace Gym.Station;

/// <summary>The update of the gym is the server's: a station passes everything on when the server answers.</summary>
public sealed partial class LocalFirstGymApi
{
    public Task<UpdateStatusDto> GetUpdateStatusAsync(CancellationToken ct = default) => engine.OnlineAsync(remote.GetUpdateStatusAsync, ct);

    public Task<UpdateStatusDto> CheckForUpdateAsync(CancellationToken ct = default) => engine.OnlineAsync(remote.CheckForUpdateAsync, ct);

    public Task<UpdateStatusDto> StartUpdateAsync(StartUpdateRequest request, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.StartUpdateAsync(request, c), ct);

    public Task<UpdateStatusDto> StartUpdateAtAnyHourAsync(StartUpdateRequest request, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.StartUpdateAtAnyHourAsync(request, c), ct);

    public Task<UpdateSettingsDto> GetUpdateSettingsAsync(CancellationToken ct = default) => engine.OnlineAsync(remote.GetUpdateSettingsAsync, ct);

    public Task<UpdateSettingsDto> SaveUpdateSettingsAsync(SaveUpdateSettingsRequest request, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.SaveUpdateSettingsAsync(request, c), ct);
}
