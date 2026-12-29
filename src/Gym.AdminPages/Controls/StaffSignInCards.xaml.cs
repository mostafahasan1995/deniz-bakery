using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.UI;

namespace Gym.Admin.Controls;

/// <summary>The staff cards and the name field of the sign-in page (<see cref="StaffSignInLogic"/>); it only asks for punches.</summary>
public partial class StaffSignInCards : UserControl
{
    private IReadOnlyList<AttendanceDayDto> days = [];
    private IReadOnlyList<StaffSignInCard> shown = [];

    public StaffSignInCards()
    {
        InitializeComponent();
        ApplyLanguage();
    }

    /// <summary>A card was tapped, or Enter pressed on a name or an ID number.</summary>
    public event EventHandler<PunchRequest>? PunchRequested;

    /// <summary>The station name sent with each punch.</summary>
    public Func<string> Station { get; set; } = () => "Admin";

    /// <summary>Under the open camera: only the field and the cards, so that cards still fit on a small screen.</summary>
    public bool Compact
    {
        set => TitleRow.Visibility = HintText.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
    }

    public void Load(IReadOnlyList<AttendanceDayDto> today)
    {
        days = today;
        Render();
    }

    public void ApplyLanguage()
    {
        ThemeAssist.SetPlaceholder(NameBox, StaffSignInText.Placeholder.For(UiLanguage.Current));
        Render();
    }

    /// <summary>After an answer on the kiosk's card the field is empty for the next person.</summary>
    public void ClearName()
    {
        if (NameBox.Text.Length > 0)
        {
            NameBox.Clear();
            Render();
        }
    }

    internal void TypeForSmoke(string text)
    {
        NameBox.Text = text;
        Render();
    }

    private void Render()
    {
        var language = UiLanguage.Current;
        shown = StaffSignInLogic.Cards(days, NameBox.Text, language);
        CardList.ItemsSource = shown;
        NoMatchText.Visibility = shown.Count == 0 && NameBox.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        InPill.Text = Count(StaffSignInText.InNow, StaffSignInState.In, language);
        NotYetPill.Text = Count(StaffSignInText.NotYet, StaffSignInState.NotYet, language);
    }

    private string Count(LocalText text, StaffSignInState state, AppLanguage language) =>
        BidiText.FixNumbers(text.Format(language, days.Count(d => StaffSignInLogic.StateOf(d) == state)), language);

    private void OnSearchChanged(object? sender, EventArgs e) => Render();

    private void OnNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        Render();
        if (StaffSignInLogic.RequestFor(NameBox.Text, shown, Station()) is { } request)
        {
            PunchRequested?.Invoke(this, request);
        }
    }

    private void OnCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StaffSignInCard card })
        {
            PunchRequested?.Invoke(this, new PunchRequest(Station(), StaffId: card.StaffId));
        }
    }
}
