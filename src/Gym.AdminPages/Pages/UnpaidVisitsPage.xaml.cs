using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>
/// Who came after his membership ended and did not renew, in groups by the days attended. Loads on show and again shortly after
/// a check-in or a member change anywhere (a renewal takes him off the list).
/// </summary>
public partial class UnpaidVisitsPage : PageView
{
    public const string Id = "unpaid-visits";

    private readonly DispatcherTimer refreshSoon;
    private IReadOnlyList<UnpaidMemberDto> members = [];

    public UnpaidVisitsPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        refreshSoon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        refreshSoon.Tick += async (_, _) =>
        {
            refreshSoon.Stop();
            await RefreshAsync().ConfigureAwait(true);
        };
        Loaded += (_, _) =>
        {
            Context.Live.CheckInRecorded += OnCheckIn;
            Context.Live.MemberChanged += OnMemberChanged;
        };
        Unloaded += (_, _) =>
        {
            Context.Live.CheckInRecorded -= OnCheckIn;
            Context.Live.MemberChanged -= OnMemberChanged;
            refreshSoon.Stop();
        };
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        members = await Context.Api.GetUnpaidVisitsAsync(cancellationToken).ConfigureAwait(true);
        Render();
    }

    public override void OnLanguageChanged() => Render();

    /// <summary>Smoke screenshots: the notice of the day's first opening, over the list.</summary>
    internal async Task ShowNoticeForSmokeAsync()
    {
        if (await UnpaidVisitsNotice.LoadAsync(Context).ConfigureAwait(true) is { } notice)
        {
            _ = Context.Ui.ShowDialogAsync(notice.ToDialog());
        }
    }

    private void OnCheckIn(CheckInResultDto checkIn)
    {
        if (checkIn.Result == CheckInResult.Expired)
        {
            RefreshSoon();
        }
    }

    private void OnMemberChanged(MemberChangedEvent change) => RefreshSoon();

    /// <summary>The live events come on another thread, often several together: one reload for them.</summary>
    private void RefreshSoon() => _ = Dispatcher.InvokeAsync(() =>
    {
        refreshSoon.Stop();
        refreshSoon.Start();
    });

    private async Task RefreshAsync()
    {
        try
        {
            await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A refresh in the background that fails keeps the list on screen; the next one tries again.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private void Render()
    {
        var language = Context.Language;
        var counts = members.GroupBy(m => UnpaidGroups.Of(m.Days)).ToDictionary(g => g.Key, g => g.Count());
        var rows = members.Select(m =>
        {
            var group = UnpaidGroups.Of(m.Days);
            return new UnpaidRow(
                UnpaidGroups.LabelWithCount(group, counts[group], language),
                m.FullName,
                BidiText.HasRtl(m.FullName) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                m.MemberNoText,
                PhoneText.Format(m.Phone),
                DateText.ShortDate(m.EndDate, language),
                DateText.ShortDate(m.FirstVisit, language),
                DateText.ShortDate(m.LastVisit, language),
                AdminText.Days(m.Days, language),
                group switch
                {
                    UnpaidGroup.ThreeOrMore => PillTone.Bad,
                    UnpaidGroup.Two => PillTone.Warning,
                    _ => PillTone.Neutral,
                });
        }).ToList();

        // The list comes with the most days first, so the groups are in order too.
        var view = new ListCollectionView(rows);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(UnpaidRow.Group)));
        MemberGrid.ItemsSource = view;
        MemberGrid.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}

/// <summary>One line of the list, in the current language.</summary>
internal sealed record UnpaidRow(
    string Group, string Name, FlowDirection NameDirection, string Number, string Phone, string Ended, string First, string Last, string Days, PillTone Tone);
