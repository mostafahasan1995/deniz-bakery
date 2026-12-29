using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Client;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Line icons of the accounting pages (24 x 24 grid, like <see cref="UiIcons"/>).</summary>
public static class AccountingIcons
{
    /// <summary>A calculator (the group).</summary>
    public static Geometry Calculator { get; } = Make("M6,3.5 H18 A1.5,1.5 0 0 1 19.5,5 V19 A1.5,1.5 0 0 1 18,20.5 H6 A1.5,1.5 0 0 1 4.5,19 V5 A1.5,1.5 0 0 1 6,3.5 Z M8,7 H16 V10 H8 Z M8.5,13.5 h0.01 M12,13.5 h0.01 M15.5,13.5 h0.01 M8.5,17 h0.01 M12,17 h0.01 M15.5,17 h0.01");

    /// <summary>A safe (cash boxes).</summary>
    public static Geometry Safe { get; } = Make("M5,4 H19 A1.5,1.5 0 0 1 20.5,5.5 V17 A1.5,1.5 0 0 1 19,18.5 H5 A1.5,1.5 0 0 1 3.5,17 V5.5 A1.5,1.5 0 0 1 5,4 Z M12,8 a3.2,3.2 0 1 0 0.01,0 M12,9.8 V11.2 M6.5,18.5 V20.5 M17.5,18.5 V20.5");

    /// <summary>A paper with an arrow both ways (vouchers).</summary>
    public static Geometry Exchange { get; } = Make("M4,8 H18 M14.5,4.5 L18,8 L14.5,11.5 M20,16 H6 M9.5,12.5 L6,16 L9.5,19.5");

    /// <summary>A truck (suppliers).</summary>
    public static Geometry Truck { get; } = Make("M3,6 H14 V16 H3 Z M14,9.5 H18 L21,12.5 V16 H14 M7,16 a2,2 0 1 0 0.01,0 M17.5,16 a2,2 0 1 0 0.01,0");

    /// <summary>A building with a roof (warehouses).</summary>
    public static Geometry Warehouse { get; } = Make("M3.5,9.5 L12,4.5 L20.5,9.5 V19.5 H3.5 Z M7.5,19.5 V12.5 H16.5 V19.5 M7.5,16 H16.5");

    /// <summary>A pie (section profit).</summary>
    public static Geometry Pie { get; } = Make("M12,3.5 A8.5,8.5 0 1 0 20.5,12 H12 Z M15,3.9 A8.5,8.5 0 0 1 20.1,9 H15 Z");

    private static Geometry Make(string pathData)
    {
        var geometry = Geometry.Parse(pathData);
        geometry.Freeze();
        return geometry;
    }
}

/// <summary>Small pieces the accounting pages share (A1).</summary>
internal static class AccountingUi
{
    public static bool Allows(PageView page, params string[] names) => page.Context.Session.Access.AllowsAny(names);

    /// <summary>A button with an icon in the current language (made again when the language changes).</summary>
    public static Button Button(LocalText text, Geometry icon, string style, Func<Task> click)
    {
        var button = new Button { Content = text.Current };
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
        ThemeAssist.SetIcon(button, icon);
        button.Click += async (_, _) => await click().ConfigureAwait(true);
        return button;
    }

    /// <summary>Runs a call; a failure is shown as a toast and gives null.</summary>
    public static async Task<T?> TryAsync<T>(PageView page, Func<Task<T>> work)
        where T : class
    {
        try
        {
            return await work().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Any failure is shown as a toast; the page stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            page.Context.Ui.Toast(H2Errors.Describe(ex, page.Context.Language), ToastKind.Error);
            return null;
        }
    }

    /// <summary>After saving: the message, or the warnings when there are any (they say "saved" themselves).</summary>
    public static void Saved(PageContext context, string message, IReadOnlyList<AccountingWarningDto>? warnings = null)
    {
        if (warnings is not { Count: > 0 })
        {
            context.Ui.Toast(message);
            return;
        }

        foreach (var warning in warnings)
        {
            context.Ui.Toast(AccountingFormat.Warning(warning, context.Language), ToastKind.Warning);
        }
    }

    /// <summary>The boxes to choose from, by name (the bank ones last).</summary>
    public static IReadOnlyList<Choice> BoxChoices(IEnumerable<CashBoxDto> boxes, AppLanguage language) =>
        boxes.Where(b => b.IsActive).OrderBy(b => b.Kind).ThenBy(b => b.Id).Select(b => new Choice(b.Id, HrFormat.Name(b.NameEn, b.NameAr, language))).ToList();

    /// <summary>The boxes this login may pay out of: a cashier only his own (the server hides the balance of the others and refuses them).</summary>
    public static IReadOnlyList<CashBoxDto> PayBoxes(IEnumerable<CashBoxDto> boxes) => boxes.Where(b => !b.BalanceHidden).ToList();

    public static IReadOnlyList<Choice> SectionChoices(IEnumerable<SectionDto> sections, LocalText none, AppLanguage language, int? current = null) =>
        sections.Where(s => s.IsActive || s.Id == current).OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
            .Select(s => new Choice(s.Id, HrFormat.Name(s.NameEn, s.NameAr, language)))
            .Prepend(new Choice(null, none.For(language)))
            .ToList();

    /// <summary>Shows what the chosen box holds under the picker.</summary>
    public static void ShowBalance(FormField field, ComboBox box, IReadOnlyList<CashBoxDto> boxes)
    {
        void Update()
        {
            var language = UiLanguage.Current;
            var chosen = boxes.FirstOrDefault(b => b.Id == FinanceUi.SelectedId(box));
            field.Hint = box.Items.Count == 0 ? AccountingErrors.NotOwnBox.For(language) : chosen is null or { BalanceHidden: true } ? null : AccountingUiText.BoxHolds.Format(language, AccountingFormat.Pair(chosen.Balance, language));
        }

        box.SelectionChanged += (_, _) => Update();
        Update();
    }

    /// <summary>
    /// "Cancel …?" with the reason to write. <paramref name="run"/> does it; the result is what it gave, or null when the
    /// person changed their mind. <paramref name="message"/>: what it does, instead of the usual words.
    /// </summary>
    public static async Task<T?> CancelAsync<T>(PageView page, LocalText title, LocalText button, Func<CancelRequest, Task<T>> run, LocalText? message = null)
        where T : class
    {
        var context = page.Context;
        var language = context.Language;
        var reason = Forms.Text(AccountingUiText.Reason, maxLength: 200);
        T? result = null;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = title,
            Message = message ?? AccountingUiText.CancelMessage,
            Content = reason.Field,
            PrimaryText = button,
            SecondaryText = AccountingUiText.KeepIt,
            Tone = DialogTone.Danger,
            OnPrimary = async () =>
            {
                var (text, error) = FormChecks.Required(reason.Box.Text);
                reason.Field.Error = error?.For(language);
                if (text is null)
                {
                    return false;
                }

                result = await TryAsync(page, () => run(new CancelRequest(text))).ConfigureAwait(true);
                if (result is null)
                {
                    return false;
                }

                context.Ui.Toast(AccountingUiText.CancelledToast);
                return true;
            },
        }).ConfigureAwait(true);
        return result;
    }
}
