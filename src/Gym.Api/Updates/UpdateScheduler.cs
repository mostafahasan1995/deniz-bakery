using Microsoft.Extensions.Options;

namespace Gym.Api.Updates;

/// <summary>Asks once a minute whether a look for a new release is due: only at its two times, not at the start (<see cref="UpdateCenter.CheckIfDueAsync"/>).</summary>
internal sealed class UpdateScheduler(UpdateCenter updates, IOptions<UpdateOptions> options, ILogger<UpdateScheduler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.ScheduleEnabled)
        {
            return;
        }

        try
        {
            await Task.Delay(options.Value.StartupDelay, stoppingToken);
            await TryAsync(() =>
            {
                updates.TidyUp();
                return Task.CompletedTask;
            });
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
            do
            {
                await TryAsync(() => updates.CheckIfDueAsync(stoppingToken));
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is stopping.
        }
    }

    private async Task TryAsync(Func<Task> step)
    {
        try
        {
            await step();
        }
#pragma warning disable CA1031 // Looking for updates never stops the server; it is logged.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Looking for updates failed.");
        }
    }
}
