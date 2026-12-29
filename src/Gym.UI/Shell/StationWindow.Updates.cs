using System.IO;
using System.Net.Http;
using System.Windows.Threading;
using Gym.Client;
using Gym.Contracts;
using Gym.UI.Updates;
using Gym.Updates;

namespace Gym.UI.Shell;

/// <summary>
/// The one-press update in every app (docs/PLAN.md "One-press update"): the button (permission <c>system.update</c>, only
/// while a checked release waits on the server), the small notice about its download, the warning before the server restarts,
/// and the station's own two-minute notice, which never cuts off work that is not saved.
/// </summary>
public sealed partial class StationWindow
{
    private static readonly TimeSpan UpdatePoll = TimeSpan.FromMinutes(5);

    /// <summary>While the server downloads (the live events carry the progress) or installs.</summary>
    private static readonly TimeSpan UpdatePollWhileBusy = TimeSpan.FromSeconds(10);

    private readonly UpdateBar updateBar = new();
    private readonly StationNotice stationNotice = new();
    private readonly DownloadNotice downloadNotice = new();
    private DispatcherTimer? updateTimer;
    private StationFiles? stationFiles;
    private AppAnswer? lastAnswer;
    private TaskCompletionSource? closingSoon;

    private DateTime nextUpdatePoll;
    private bool updatePolling;
    private UpdateStatusDto? updateStatus;
    private (string Version, DateTimeOffset At)? serverUpdate;

    /// <summary>A dialog, a running call or a page with work that is not saved: this PC's update waits.</summary>
    internal bool HasUnfinishedWork => Overlay.HasDialog || (Overlay.IsBusy && closingSoon is null) || Shell?.HasUnfinishedWork == true;

    private void StartUpdateNotices()
    {
        updateBar.NowPressed += (_, _) =>
        {
            stationNotice.Now(DateTimeOffset.Now);
            TickStationNotice();
        };
        updateBar.LaterPressed += (_, _) =>
        {
            stationNotice.Later(DateTimeOffset.Now);
            TickStationNotice();
        };
        if (services.IsSample)
        {
            return;
        }

        try
        {
            if (ProductInfo.TryLoadInstalled(UpdateInProgressWindow.AppFolder) is { } product)
            {
                stationFiles = new StationFiles(
                    new UpdateFolders(UpdateInProgressWindow.AppFolder, SetupRole.Station),
                    Path.Combine(product.ProgramData, StationFiles.AnswersFolderName));
                stationFiles.DeleteOldAnswers(DateTimeOffset.Now);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            // No notice on this PC: the updater then waits three minutes for the silent app and goes on.
        }

        updateTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        updateTimer.Tick += (_, _) =>
        {
            TickStationNotice();
            if (DateTime.UtcNow >= nextUpdatePoll)
            {
                _ = RefreshUpdateAsync();
            }
        };
        updateTimer.Start();
    }

    private void StopUpdateNotices()
    {
        updateTimer?.Stop();
        if (lastAnswer is not null)
        {
            stationFiles?.DeleteAnswer(Environment.ProcessId);
        }
    }

    // This PC (the station's updater service and this app talk through two small files)

    private void TickStationNotice()
    {
        var now = DateTimeOffset.Now;
        if (stationFiles is { } files)
        {
            var status = files.ReadStatus();
            var answer = stationNotice.Tick(now, status, status?.OfferId is not null && HasUnfinishedWork);
            try
            {
                if (answer is { } kind)
                {
                    // Every ten seconds is enough while nothing changes; the service trusts an answer for thirty.
                    if (lastAnswer is not { } last || last.Answer != kind || last.OfferId != status!.OfferId || now - last.At >= TimeSpan.FromSeconds(10))
                    {
                        lastAnswer = new AppAnswer { ProcessId = Environment.ProcessId, OfferId = status!.OfferId!, Answer = kind, At = now };
                        files.WriteAnswer(lastAnswer);
                    }
                }
                else if (lastAnswer is not null)
                {
                    lastAnswer = null;
                    files.DeleteAnswer(Environment.ProcessId);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The service then takes this app as silent and goes on after three minutes.
            }
        }

        ShowUpdateBar(now);
    }

    private void ShowUpdateBar(DateTimeOffset now)
    {
        // From "Go" until the setup closed this app nothing new can be started; free again when the update did not happen.
        var going = stationNotice.State == NoticeState.Going || (closingSoon is not null && stationFiles?.HasJob == true);
        if (going && closingSoon is null)
        {
            closingSoon = new TaskCompletionSource();
            _ = Overlay.RunBusyAsync(() => closingSoon.Task, UpdateText.StationGoing);
        }
        else if (!going && closingSoon is { } closing)
        {
            closingSoon = null;
            closing.TrySetResult();
        }

        if (stationNotice is { State: NoticeState.Counting, Version: { } next })
        {
            updateBar.ShowText(UpdateText.StationCounting, true, next, UpdateBar.Clock(stationNotice.Left));
        }
        else if (stationNotice is { State: NoticeState.WaitingForWork, Version: { } waiting })
        {
            updateBar.ShowText(UpdateText.StationWaiting, false, waiting);
        }
        else if (serverUpdate is { } server && server.At > now)
        {
            updateBar.ShowText(UpdateText.ServerSoon, false, server.Version, UpdateBar.Clock(server.At - now));
        }
        else
        {
            serverUpdate = null;
            updateBar.Hide();
        }
    }

    /// <summary>Smoke screenshots: the two-minute notice (null: gone).</summary>
    internal void ShowStationNoticeForSmoke(string? version)
    {
        var now = DateTimeOffset.Now;
        stationNotice.Tick(now, version is null ? null : new StationStatus { Version = version, OfferId = "sample", OfferedAt = now }, false);
        ShowUpdateBar(now);
    }

    /// <summary>Smoke screenshots: the small form of the download's notice.</summary>
    internal void ChangeDownloadNoticeSizeForSmoke()
    {
        downloadNotice.ChangeSize();
        Shell?.DownloadView.Refresh();
    }

    // The gym's server

    private bool MayUpdate => context?.Session.Access.Allows(PermissionNames.SystemUpdate) == true;

    /// <summary>Asks the server which release waits. A server that does not answer changes nothing on the screen.</summary>
    internal async Task RefreshUpdateAsync()
    {
        if (updatePolling || context is not { } current || Shell is not { } shell)
        {
            return;
        }

        var isBusy = updateStatus?.IsInstalling == true || downloadNotice.State == DownloadNoticeState.Downloading;
        nextUpdatePoll = DateTime.UtcNow + (isBusy ? UpdatePollWhileBusy : UpdatePoll);
        if (!MayUpdate)
        {
            shell.ShowUpdate(null);
            downloadNotice.Take(null);
            shell.DownloadView.Show(downloadNotice);
            return;
        }

        updatePolling = true;
        try
        {
            var status = await api.GetUpdateStatusAsync().ConfigureAwait(true);
            if (ReferenceEquals(context, current))
            {
                ShowUpdateStatus(shell, status);
            }
        }
        catch (Exception ex) when (ex is GymApiException or HttpRequestException or TaskCanceledException)
        {
            // Off, busy, restarting, or older than this feature: asked again later.
        }
        finally
        {
            updatePolling = false;
        }
    }

    private void ShowUpdateStatus(AppShell shell, UpdateStatusDto status)
    {
        // The result once: to those who saw the update run.
        if (updateStatus is { IsInstalling: true } && !status.IsInstalling && status.LastResult is { } result && result.At != updateStatus.LastResult?.At)
        {
            Overlay.Toast(
                UpdateText.With(UpdateText.ForOutcome(result.Outcome), result.To),
                result.Outcome == UpdateOutcomeKind.Succeeded ? ToastKind.Success : ToastKind.Error);
        }

        updateStatus = status;
        shell.ShowUpdate(status);
        downloadNotice.Take(status);
        shell.DownloadView.Show(downloadNotice);
        if (status.IsInstalling || status.Download is not null)
        {
            nextUpdatePoll = DateTime.UtcNow + UpdatePollWhileBusy;
        }
    }

    /// <summary>The button: asks once, then the server does the rest.</summary>
    internal async Task PressUpdateAsync()
    {
        if (updateStatus is not { AvailableVersion: { } version, IsInstalling: false } || Overlay.HasDialog || Shell is not { } shell)
        {
            return;
        }

        await Overlay.ShowDialogAsync(new DialogRequest
        {
            Title = UpdateText.With(UpdateText.ConfirmTitle, version),
            Message = UpdateText.ConfirmText,
            PrimaryText = UpdateText.ConfirmButton,
            SecondaryText = CommonText.Cancel,
            Tone = DialogTone.Gold,
            OnPrimary = async () =>
            {
                try
                {
                    ShowUpdateStatus(shell, await api.StartUpdateAsync(new StartUpdateRequest(version)).ConfigureAwait(true));
                }
                catch (GymApiException ex) when (ex.Code is "update_changed" or "update_running" or "update_not_approved")
                {
                    Overlay.ShowError(ex);
                    nextUpdatePoll = default;
                }

                return true;
            },
        }).ConfigureAwait(true);
    }

    /// <summary>At most once a second while the server downloads; at the end the status says how it ended.</summary>
    private void OnUpdateDownload(UpdateDownloadEvent update) =>
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (Shell is not { } shell || !MayUpdate)
            {
                return;
            }

            if (update.IsOver)
            {
                nextUpdatePoll = default; // also when a question is on its way now
                _ = RefreshUpdateAsync();
                return;
            }

            if (downloadNotice.State != DownloadNoticeState.Downloading)
            {
                nextUpdatePoll = DateTime.UtcNow + UpdatePollWhileBusy;
            }

            downloadNotice.Take(update.Received, update.Total);
            shell.DownloadView.Show(downloadNotice);
        });

    private void OnUpdateStarting(UpdateStartingEvent update) =>
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (context is null)
            {
                return;
            }

            if (api is ILocalFirstApi && !UpdateInProgressWindow.IsServerPc)
            {
                Overlay.Toast(UpdateText.ServerSoonStation, ToastKind.Info);
            }
            else
            {
                serverUpdate = (update.Version, DateTimeOffset.Now.AddSeconds(update.Seconds));
                ShowUpdateBar(DateTimeOffset.Now);
            }

            nextUpdatePoll = default;
        });
}
