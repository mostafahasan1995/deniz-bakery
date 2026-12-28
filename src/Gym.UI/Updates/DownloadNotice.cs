using Gym.Contracts;

namespace Gym.UI.Updates;

internal enum DownloadNoticeState
{
    None,

    /// <summary>The server downloads a new release now.</summary>
    Downloading,

    /// <summary>It is here and checked: the update button shows.</summary>
    Ready,

    /// <summary>It did not finish; the server goes on with it at its next look.</summary>
    Unfinished,
}

/// <summary>
/// What the small notice about a new release says (the control is <see cref="DownloadNoticeView"/>). It comes when a download
/// begins or runs already, can be made small or closed, and after that comes back only once, for the end of the download.
/// </summary>
internal sealed class DownloadNotice
{
    private bool closed;
    private DateTime? closedLook;

    public DownloadNoticeState State { get; private set; }

    /// <summary>The bytes that are here, and all of them.</summary>
    public (long Received, long Total) Progress { get; private set; }

    /// <summary>The server's answer about a download that did not finish.</summary>
    public UpdateStatusDto? Unfinished { get; private set; }

    public bool IsSmall { get; private set; }

    public bool IsVisible => State != DownloadNoticeState.None && !closed;

    /// <summary>An answer of the server; null: nobody is signed in, or without the permission to update.</summary>
    public void Take(UpdateStatusDto? status)
    {
        if (status is null || status.IsInstalling)
        {
            State = DownloadNoticeState.None;
        }
        else if (status.Download is { } download)
        {
            Take(download.Received, download.Total);
        }
        else if (status.UnfinishedVersion is not null)
        {
            // Every look that fails is an end of its own; one that was closed stays closed.
            if (State != DownloadNoticeState.Unfinished || Unfinished?.LastCheckAt != status.LastCheckAt)
            {
                closed = closedLook is not null && closedLook == status.LastCheckAt;
            }

            State = DownloadNoticeState.Unfinished;
            Unfinished = status;
            IsSmall = false;
        }
        else if (status.AvailableVersion is null)
        {
            State = DownloadNoticeState.None;
        }
        else if (State is DownloadNoticeState.Downloading or DownloadNoticeState.Unfinished)
        {
            // Only for those who saw the download: the others have the button itself.
            State = DownloadNoticeState.Ready;
            closed = IsSmall = false;
        }
    }

    /// <summary>The download goes on.</summary>
    public void Take(long received, long total)
    {
        if (State != DownloadNoticeState.Downloading)
        {
            State = DownloadNoticeState.Downloading;
            closed = IsSmall = false;
        }

        Progress = (received, total);
    }

    public void ChangeSize() => IsSmall = !IsSmall && State == DownloadNoticeState.Downloading;

    public void Close()
    {
        closed = true;
        if (State == DownloadNoticeState.Unfinished)
        {
            closedLook = Unfinished?.LastCheckAt;
        }
    }
}
