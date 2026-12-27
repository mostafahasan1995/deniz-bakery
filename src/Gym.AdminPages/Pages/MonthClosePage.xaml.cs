using System.Windows;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Month close.</summary>
public partial class MonthClosePage : PageView
{
    private IReadOnlyList<MonthLine> months = [];

    public MonthClosePage(PageContext context)
        : base(context)
    {
        InitializeComponent();
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        months = AccountingLists.Months(await Context.Api.GetMonthClosesAsync(cancellationToken).ConfigureAwait(true), FinanceUi.Today);
        Render();
    }

    public override void OnLanguageChanged() => Render();

    /// <summary>Smoke screenshots: closing last month.</summary>
    internal void CloseForSmoke()
    {
        if (months.FirstOrDefault(m => !m.IsClosed && m.CanClose(FinanceUi.Today)) is { } month)
        {
            _ = ChangeAsync(month);
        }
    }

    private void Render()
    {
        var language = Context.Language;
        MonthsGrid.ItemsSource = months.Select(m => new MonthRow(
            m,
            FinanceMonths.Name(m.Year, m.Month, language),
            (m.IsClosed ? MonthCloseText.ClosedState : MonthCloseText.OpenState).For(language),
            m.IsClosed ? PillTone.Gold : PillTone.Neutral,
            Detail(m, language),
            (m.IsClosed ? MonthCloseText.Reopen : MonthCloseText.Close).For(language),
            m.IsClosed || m.CanClose(FinanceUi.Today) ? Visibility.Visible : Visibility.Collapsed)).ToList();
    }

    private static string Detail(MonthLine month, AppLanguage language)
    {
        if (month.Record is not { } record)
        {
            return "";
        }

        var text = record is { IsClosed: false, ReopenedAt: { } reopened }
            ? MonthCloseText.ReopenedBy.Format(language, DateText.ShortDate(HrFormat.LocalDay(reopened), language), record.ReopenedBy ?? "")
            : MonthCloseText.ClosedBy.Format(language, DateText.ShortDate(HrFormat.LocalDay(record.ClosedAt), language), record.ClosedBy);
        return string.IsNullOrWhiteSpace(record.Note) ? text : AccountingUiText.Joined.Format(language, text, record.Note);
    }

    private async Task ChangeAsync(MonthLine month)
    {
        var language = Context.Language;
        var name = FinanceUi.Both(l => FinanceMonths.Name(month.Year, month.Month, l));
        var note = Forms.Text(FinanceText.NoteOptional, maxLength: 200);
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = FinanceUi.Both(l => (month.IsClosed ? MonthCloseText.ReopenTitle : MonthCloseText.CloseTitle).Format(l, name.For(l))),
            Message = month.IsClosed ? MonthCloseText.ReopenMessage : MonthCloseText.CloseMessage,
            Content = note.Field,
            PrimaryText = month.IsClosed ? MonthCloseText.Reopen : MonthCloseText.Close,
            OnPrimary = async () =>
            {
                var request = new MonthCloseRequest(FormChecks.Optional(note.Box.Text));
                var done = await AccountingUi.TryAsync(this, () => month.IsClosed
                    ? Context.Api.ReopenMonthAsync(month.Year, month.Month, request)
                    : Context.Api.CloseMonthAsync(month.Year, month.Month, request)).ConfigureAwait(true);
                await ReloadAsync().ConfigureAwait(true); // also after a failure: another PC may have changed it
                if (done is null)
                {
                    return false;
                }

                Context.Ui.Toast((month.IsClosed ? MonthCloseText.Reopened : MonthCloseText.Closed).Format(language, name.For(language)));
                return true;
            },
        }).ConfigureAwait(true);
    }

    private async Task ReloadAsync()
    {
        try
        {
            await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Any failure is shown as a toast; the page stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Context.Ui.ShowError(ex);
        }
    }

    private async void OnActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MonthRow row })
        {
            await ChangeAsync(row.Month).ConfigureAwait(true);
        }
    }

    public sealed record MonthRow(MonthLine Month, string Name, string State, PillTone Tone, string Detail, string Action, Visibility ActionVisibility);
}
