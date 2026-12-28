using Gym.Contracts;

namespace Gym.Client;

/// <summary>The one-press update of the whole gym (docs/PLAN.md "One-press update").</summary>
public partial interface IGymApi
{
    /// <summary>The gym's version and the release that waits (permission system.update or settings).</summary>
    Task<UpdateStatusDto> GetUpdateStatusAsync(CancellationToken ct = default);

    /// <summary>Looks for a new release now; answers at once, the status shows when it is done.</summary>
    Task<UpdateStatusDto> CheckForUpdateAsync(CancellationToken ct = default);

    /// <summary>Moves the gym to the release that waits (<c>update_changed</c>, <c>update_running</c>, <c>update_outside_hours</c>).</summary>
    Task<UpdateStatusDto> StartUpdateAsync(StartUpdateRequest request, CancellationToken ct = default);

    /// <summary>The manager's button in the settings: the same at any hour (permissions system.update and settings).</summary>
    Task<UpdateStatusDto> StartUpdateAtAnyHourAsync(StartUpdateRequest request, CancellationToken ct = default);

    Task<UpdateSettingsDto> GetUpdateSettingsAsync(CancellationToken ct = default);

    /// <summary>The daily time, the addresses and the hours of the button (<c>update_address_invalid</c>).</summary>
    Task<UpdateSettingsDto> SaveUpdateSettingsAsync(SaveUpdateSettingsRequest request, CancellationToken ct = default);
}
