using System.Windows;
using System.Windows.Controls;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;

namespace Gym.Admin.Controls;

/// <summary>A box, supplier or person in the list. <see cref="Key"/> is what the page finds it by.</summary>
public sealed record AccountRow(
    string Key, string Name, string Balance, string Caption = "", string Phone = "", string? PillText = null, PillTone PillTone = PillTone.Neutral, bool IsBad = false, bool IsQuiet = false)
{
    public Visibility PillVisibility => PillText is null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility CaptionVisibility => string.IsNullOrEmpty(Caption) ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>The list and statement layout shared by the Cash boxes, Suppliers and Debts pages (A1).</summary>
public partial class AccountsView : UserControl
{
    private IReadOnlyList<AccountRow> rows = [];
    private bool updating;

    public AccountsView()
    {
        InitializeComponent();
    }

    /// <summary>Another account was chosen.</summary>
    public event EventHandler? SelectedChanged;

    /// <summary>"Show the settled / stopped ones" was switched.</summary>
    public event EventHandler? MoreChanged;

    public StatementView Statement => StatementPart;

    /// <summary>The key of the chosen account.</summary>
    public string? SelectedKey { get; private set; }

    public bool ShowsMore => MoreCheck.IsChecked == true;

    public bool HasSearch
    {
        set => Search.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The total over the list as a figure to read at a glance (the money in all boxes), not a caption.</summary>
    public void EmphasizeTotal()
    {
        ListTotal.SetResourceReference(StyleProperty, "Text.Strong");
        ListTotal.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Gold");
        ListTotal.FontSize = 17;
    }

    /// <summary>Fills the list and keeps the choice (else the first row). The page then shows the statement.</summary>
    public void SetAccounts(string title, string total, IReadOnlyList<AccountRow> accounts, string empty, string? more = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        rows = accounts;
        ListTitle.Text = title;
        ListTotal.Text = total;
        ListEmpty.Text = empty;
        MoreCheck.Content = more;
        MoreCheck.Visibility = more is null ? Visibility.Collapsed : Visibility.Visible;
        if (accounts.All(a => a.Key != SelectedKey))
        {
            SelectedKey = accounts.Count > 0 ? accounts[0].Key : null;
        }

        Fill();
    }

    /// <summary>Chooses an account before the list is filled again.</summary>
    public void Select(string key)
    {
        SelectedKey = key;
        Fill();
    }

    /// <summary>The chosen account's name and a line about it.</summary>
    public void SetHeader(string title, string caption)
    {
        AccountTitle.Text = title;
        AccountCaption.Text = caption;
        AccountCaption.Visibility = string.IsNullOrEmpty(caption) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The buttons over the list and over the statement (built again in the current language).</summary>
    public void SetActions(IEnumerable<Button> list, IEnumerable<Button> account)
    {
        Put(ListActionsPanel, list);
        Put(ActionsPanel, account);
    }

    private static void Put(WrapPanel panel, IEnumerable<Button> buttons)
    {
        panel.Children.Clear();
        foreach (var button in buttons)
        {
            button.Margin = new Thickness(0, 0, 8, 6);
            panel.Children.Add(button);
        }

        panel.Visibility = panel.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Fill()
    {
        var query = SearchText.NormalizeDigits(Search.Text.Trim());
        var shown = rows
            .Where(r => query.Length == 0
                        || r.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                        || r.Phone.Replace(" ", "", StringComparison.Ordinal).Contains(query.Replace(" ", "", StringComparison.Ordinal), StringComparison.Ordinal))
            .ToList();
        updating = true;
        AccountsList.ItemsSource = shown;
        AccountsList.SelectedItem = shown.FirstOrDefault(r => r.Key == SelectedKey);
        updating = false;
        ListEmpty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearchChanged(object? sender, EventArgs e) => Fill();

    private void OnMoreClick(object sender, RoutedEventArgs e) => MoreChanged?.Invoke(this, EventArgs.Empty);

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || AccountsList.SelectedItem is not AccountRow row || row.Key == SelectedKey)
        {
            return;
        }

        SelectedKey = row.Key;
        SelectedChanged?.Invoke(this, EventArgs.Empty);
    }
}
