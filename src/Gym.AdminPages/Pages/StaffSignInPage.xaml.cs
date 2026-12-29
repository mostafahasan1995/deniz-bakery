using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Camera;
using Gym.Client;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Attendance;
using Gym.UI.Hardware;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>
/// Sign in staff (the bakery's one PC): the shared kiosk (<see cref="StaffKioskView"/>) with three ways: the staff QR card
/// (USB scanner, or the webcam after "Open the camera"), a typed name or ID number, or a tap on the person's card. The
/// cards show who is in and who has not signed in yet, and follow the live punches. The punch rules are the server's
/// (<c>PunchAsync</c>), as in the kiosk window. Needs <see cref="PermissionNames.StaffAttendance"/>; the cards also need
/// <see cref="PermissionNames.Attendance"/> (without it the kiosk keeps its own list).
/// </summary>
public partial class StaffSignInPage : PageView
{
    public const string Id = "staff-sign-in";

    private readonly StaffKioskView kiosk;
    private readonly StaffSignInCards cards = new();
    private readonly CameraView camera = new();
    private readonly Button cameraButton = new();
    private KioskWindow? fullScreen;
    private bool cameraOpen;

    public StaffSignInPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        cards.Station = () => Context.StationName;
        cameraButton.SetResourceReference(StyleProperty, "Button.Secondary");
        ThemeAssist.SetIcon(cameraButton, UiIcons.Camera);
        cameraButton.Click += (_, _) => ToggleCamera();
        kiosk = new StaffKioskView(new StationKioskBackend(Context.Api), FingerprintDevice.Reader, () => Context.StationName, Context.IsSample)
        {
            HeaderExtra = cameraButton,
        };
        kiosk.FullScreenToggleRequested += (_, _) => OpenFullScreen();
        kiosk.Answered += async (_, _) =>
        {
            cards.ClearName();
            await LoadCardsAsync().ConfigureAwait(true);
        };
        cards.PunchRequested += async (_, request) => await kiosk.PunchAsync(request).ConfigureAwait(true);
        KioskHost.Content = kiosk;
        RenderCameraButton();
        Loaded += (_, _) => Context.Live.StaffPunched += OnStaffPunched;
        Unloaded += (_, _) =>
        {
            Context.Live.StaffPunched -= OnStaffPunched;
            fullScreen?.Close();
            CloseCamera();
        };
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        await kiosk.LoadAsync(cancellationToken).ConfigureAwait(true);
        await LoadCardsAsync(cancellationToken).ConfigureAwait(true);
    }

    public override void OnLanguageChanged()
    {
        kiosk.ApplyLanguage();
        cards.ApplyLanguage();
        camera.ApplyLanguage();
        RenderCameraButton();
    }

    /// <summary>Smoke screenshots: a punch made at a fixed time on the sample data.</summary>
    internal async Task ShowSampleAsync(KioskSampleState state)
    {
        if (Context.Api is SampleGymApi sample)
        {
            await KioskSmoke.ShowAsync(sample, kiosk, state, Context.StationName).ConfigureAwait(true);
            await LoadCardsAsync().ConfigureAwait(true);
        }
    }

    internal async Task ShowCameraForSmokeAsync()
    {
        await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
        ToggleCamera();
    }

    internal async Task TypeForSmokeAsync(string name)
    {
        await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
        cards.TypeForSmoke(name);
    }

    private async Task LoadCardsAsync(CancellationToken ct = default)
    {
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            cards.Load(await Context.Api.GetAttendanceDaysAsync(today, today, ct: ct).ConfigureAwait(true));
            kiosk.SideContent = cards;
        }
        catch (Exception ex) when (KioskErrors.IsExpected(ex) && !ct.IsCancellationRequested)
        {
            // Not allowed: the kiosk's own list instead. The server away: the kiosk says so, the cards keep the last state.
            if (KioskErrors.Classify(ex) == KioskProblem.NotAllowed)
            {
                kiosk.SideContent = null;
            }
        }
    }

    // Live events come on a background thread (also this page's own punches).
    private void OnStaffPunched(PunchDto punch) => Dispatcher.InvokeAsync(async () =>
    {
        kiosk.ApplyPunch(punch);
        await LoadCardsAsync().ConfigureAwait(true);
    });

    // The webcam is off until it is asked for: the till's PC may have none, or use the scanner.

    private void ToggleCamera()
    {
        if (cameraOpen)
        {
            CloseCamera();
            return;
        }

        cameraOpen = true;
        kiosk.CameraContent = camera;
        cards.Compact = true;
        if (Context.IsSample)
        {
            camera.ShowSample();
        }
        else
        {
            CameraFeed.Shared.Acquire(this, Context.Station.CameraName, decodeQr: true);
            CameraFeed.Shared.QrCodeFound += kiosk.OnCameraCode;
            camera.Attach(CameraFeed.Shared);
        }

        RenderCameraButton();
    }

    private void CloseCamera()
    {
        if (!cameraOpen)
        {
            return;
        }

        cameraOpen = false;
        kiosk.CameraContent = null;
        cards.Compact = false;
        if (!Context.IsSample)
        {
            CameraFeed.Shared.QrCodeFound -= kiosk.OnCameraCode;
            camera.Detach();
            CameraFeed.Shared.Release(this);
        }

        RenderCameraButton();
    }

    private void RenderCameraButton() =>
        cameraButton.Content = (cameraOpen ? StaffSignInText.CloseCamera : StaffSignInText.OpenCamera).For(UiLanguage.Current);

    // Full screen, as on a kiosk: the view moves into a window of its own; Esc or the button brings it back.
    private void OpenFullScreen()
    {
        if (fullScreen is not null || Context.IsSample)
        {
            return;
        }

        KioskHost.Content = null;
        var window = new KioskWindow(kiosk, Context.App.ScaleReference, closesOnLeave: true) { Owner = Window.GetWindow(this) };
        window.Closed += (_, _) =>
        {
            fullScreen = null;
            KioskHost.Content = kiosk;
        };
        fullScreen = window;
        window.EnterFullScreen();
        window.Show();
        window.Activate();
    }
}
