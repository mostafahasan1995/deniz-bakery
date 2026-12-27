using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;

namespace Gym.Admin.Controls;

/// <summary>What the log of all boxes is filtered by (A2). Null or empty: everything.</summary>
public sealed record LogFilter(int? BoxId = null, CashMovementType? Type = null, int? StaffId = null, string? Text = null);

/// <summary>The filters over the log of all boxes: the box, the kind of operation, the employee and a text.</summary>
internal sealed class LogFilterBar
{
    private readonly ComboBox box = new();
    private readonly ComboBox kind = new();
    private readonly ComboBox staff = new();
    private readonly SearchBox search = new() { MaxLength = 60 };
    private bool updating;

    public LogFilterBar()
    {
        var panel = new ResponsiveColumns { Columns = 4, MinColumnWidth = 118, Gap = 8, RowGap = 8 };
        foreach (var picker in new[] { box, kind, staff })
        {
            picker.FontSize = 13;
            picker.Padding = new Thickness(10, 0, 6, 0);
            picker.SelectionChanged += (_, _) =>
            {
                picker.ToolTip = (picker.SelectedItem as Choice)?.Text; // a long name is cut on a small screen
                Raise();
            };
            panel.Children.Add(picker);
        }

        search.SearchChanged += (_, _) => Raise();
        panel.Children.Add(search);
        View = panel;
    }

    public event EventHandler? Changed;

    public UIElement View { get; }

    public LogFilter Value => new(FinanceUi.SelectedId(box), Forms.Selected<CashMovementType?>(kind), FinanceUi.SelectedId(staff), string.IsNullOrWhiteSpace(search.Text) ? null : search.Text.Trim());

    /// <summary>The chosen filters in words, for the print-out ("Bar · Refund").</summary>
    public string Describe() => string.Join(
        " · ",
        new[] { box, kind, staff }.Select(b => b.SelectedItem).OfType<Choice>().Where(c => c.Value is not null).Select(c => c.Text)
            .Concat(string.IsNullOrWhiteSpace(search.Text) ? [] : [search.Text.Trim()]));

    /// <summary>Fills the lists in the language and keeps what was chosen.</summary>
    public void Fill(IReadOnlyList<CashBoxDto> boxes, IReadOnlyList<StaffNameDto> people, AppLanguage language)
    {
        updating = true;
        Put(box, CollectionsText.ColumnBox, CashBoxesText.AllBoxes, AccountingUi.BoxChoices(boxes, language), language);
        Put(kind, CollectionsText.ColumnKind, CollectionsText.AllKinds, MovementFormat.Filters.Select(f => new Choice(f.Type, f.Text.For(language))), language);
        Put(staff, AccountingUiText.ColumnBy, CollectionsText.AllStaff, people.Select(p => new Choice(p.Id, p.FullName)), language);
        ThemeAssist.SetPlaceholder(search, CollectionsText.Search.For(language));
        AutomationProperties.SetName(search, CollectionsText.Search.For(language));
        updating = false;
    }

    /// <summary>Chooses a kind (smoke screenshots).</summary>
    public void ChooseKind(CashMovementType? type)
    {
        updating = true;
        kind.SelectedItem = kind.Items.OfType<Choice>().FirstOrDefault(c => Equals(c.Value, type));
        updating = false;
    }

    private static void Put(ComboBox picker, LocalText name, LocalText all, IEnumerable<Choice> choices, AppLanguage language)
    {
        var chosen = (picker.SelectedItem as Choice)?.Value;
        var list = choices.Prepend(new Choice(null, all.For(language))).ToList();
        picker.ItemsSource = list;
        picker.SelectedItem = list.FirstOrDefault(c => Equals(c.Value, chosen)) ?? list[0];
        AutomationProperties.SetName(picker, name.For(language));
    }

    private void Raise()
    {
        if (!updating)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
