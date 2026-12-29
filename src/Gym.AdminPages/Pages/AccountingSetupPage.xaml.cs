using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>What the Accounting setup page lists.</summary>
internal enum SetupTab
{
    Boxes,
    Sections,
    Warehouses,
    Methods,
}

/// <summary>Accounting > Setup: sections, boxes and holders, warehouses, the box of each payment method.</summary>
public partial class AccountingSetupPage : PageView
{
    private readonly bool ready;
    private SetupTab tab = SetupTab.Boxes;
    private IReadOnlyList<CashBoxDto> boxes = [];
    private IReadOnlyList<SectionDto> sections = [];
    private IReadOnlyList<WarehouseDto> warehouses = [];
    private IReadOnlyList<PaymentMethodDto> methods = [];

    public AccountingSetupPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        ready = true;
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        boxes = await Context.Api.GetCashBoxesAsync(includeInactive: true, ct: cancellationToken).ConfigureAwait(true);
        sections = await Context.Api.GetSectionsAsync(includeInactive: true, ct: cancellationToken).ConfigureAwait(true);
        warehouses = await Context.Api.GetWarehousesAsync(includeInactive: true, ct: cancellationToken).ConfigureAwait(true);
        methods = await Context.Api.GetPaymentMethodsAsync(includeInactive: false, ct: cancellationToken).ConfigureAwait(true);
        Render();
    }

    public override void OnLanguageChanged() => Render();

    internal Task ShowTabForSmokeAsync(SetupTab wanted)
    {
        (wanted switch
        {
            SetupTab.Sections => SectionsTab,
            SetupTab.Warehouses => WarehousesTab,
            SetupTab.Methods => MethodsTab,
            _ => BoxesTab,
        }).IsChecked = true;
        return Task.CompletedTask;
    }

    /// <summary>Smoke screenshots: the form of the tab's first row.</summary>
    internal async Task EditForSmokeAsync(SetupTab wanted)
    {
        await ShowTabForSmokeAsync(wanted).ConfigureAwait(true);
        if ((RowsGrid.ItemsSource as IEnumerable<SetupRow>)?.LastOrDefault(r => r.EditVisibility == Visibility.Visible) is { } row)
        {
            _ = EditAsync(row.Item);
        }
    }

    private void Render()
    {
        var language = Context.Language;
        AddButton.Visibility = tab == SetupTab.Methods ? Visibility.Collapsed : Visibility.Visible;
        HintText.Text = (tab switch
        {
            SetupTab.Boxes => AccountingSetupText.HintBoxes,
            SetupTab.Sections => AccountingSetupText.HintSections,
            SetupTab.Warehouses => AccountingSetupText.HintWarehouses,
            _ => AccountingSetupText.HintMethods,
        }).For(language);

        SetupRow Row(object item, string en, string ar, string detail, bool active, bool main = false, bool editable = true) => new(
            item,
            HrFormat.Name(en, ar, language),
            language == AppLanguage.Arabic ? en : ar,
            detail,
            main ? AccountingSetupText.MainPill.For(language) : (active ? AdminText.Active : AdminText.Inactive).For(language),
            main ? PillTone.Gold : active ? PillTone.Good : PillTone.Neutral,
            editable ? Visibility.Visible : Visibility.Collapsed);

        RowsGrid.ItemsSource = tab switch
        {
            SetupTab.Boxes => boxes.Where(b => ShopParts.ShowsCashBox(b.Id, b.IsActive)).OrderBy(b => b.Kind).ThenBy(b => b.Id).Select(b => Row(b, b.NameEn, b.NameAr, BoxDetail(b, language), b.IsActive)).ToList(),
            SetupTab.Sections => sections.Where(s => ShopParts.ShowsSection(s.Id, s.IsActive)).OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
                .Select(s => Row(s, s.NameEn, s.NameAr, AccountingSetupText.WarehouseOf.Format(language, WarehouseName(s.WarehouseId, language)), s.IsActive)).ToList(),
            SetupTab.Warehouses => warehouses.Where(w => ShopParts.ShowsWarehouse(w.Id, w.IsActive)).OrderBy(w => w.SortOrder).ThenBy(w => w.Id)
                .Select(w => Row(w, w.NameEn, w.NameAr, SectionsOf(w, language), w.IsActive, w.IsMain)).ToList(),
            _ => methods.OrderBy(m => m.SortOrder).ThenBy(m => m.Id)
                .Select(m => Row(m, m.NameEn, m.NameAr, AccountingSetupText.BoxOf.Format(language, BoxOf(m, language)), m.IsActive, editable: !m.IsCash)).ToList(),
        };
    }

    private string BoxDetail(CashBoxDto box, AppLanguage language)
    {
        var parts = new List<string> { (box.Kind == CashBoxKind.Bank ? CashBoxesText.KindBank : CashBoxesText.KindCash).For(language) };
        if (sections.FirstOrDefault(s => s.Id == box.SectionId) is { } section)
        {
            parts.Add(AccountingSetupText.SectionOf.Format(language, HrFormat.Name(section.NameEn, section.NameAr, language)));
        }

        if (box.HolderName is { } holder)
        {
            parts.Add(CashBoxesText.HeldBy.Format(language, holder));
        }

        return string.Join(" · ", parts);
    }

    private string WarehouseName(int? id, AppLanguage language) =>
        warehouses.FirstOrDefault(w => w.Id == id) is { } warehouse ? HrFormat.Name(warehouse.NameEn, warehouse.NameAr, language) : AccountingSetupText.NoWarehouse.For(language);

    private string SectionsOf(WarehouseDto warehouse, AppLanguage language)
    {
        var names = sections.Where(s => s.WarehouseId == warehouse.Id && ShopParts.ShowsSection(s.Id, s.IsActive)).Select(s => HrFormat.Name(s.NameEn, s.NameAr, language)).ToList();
        return names.Count == 0 ? AdminText.Dash.For(language) : AccountingSetupText.SectionOf.Format(language, string.Join(" · ", names));
    }

    private string BoxOf(PaymentMethodDto method, AppLanguage language) =>
        method.IsCash ? AccountingSetupText.PcBox.For(language)
        : boxes.FirstOrDefault(b => b.Id == method.CashBoxId) is { } box ? HrFormat.Name(box.NameEn, box.NameAr, language)
        : AccountingSetupText.BankBox.For(language);

    private Task EditAsync(object? item) => tab switch
    {
        SetupTab.Boxes => EditBoxAsync(item as CashBoxDto),
        SetupTab.Sections => EditSectionAsync(item as SectionDto),
        SetupTab.Warehouses => EditWarehouseAsync(item as WarehouseDto),
        _ => item is PaymentMethodDto method ? EditMethodAsync(method) : Task.CompletedTask,
    };

    private async Task EditBoxAsync(CashBoxDto? box)
    {
        var language = Context.Language;
        if (await AccountingUi.TryAsync(this, () => Context.Api.GetEmployeesAsync(includeInactive: false)).ConfigureAwait(true) is not { } staff)
        {
            return;
        }

        var kind = Forms.Pick(
            AccountingSetupText.Kind,
            [new Choice(CashBoxKind.Cash, CashBoxesText.KindCash.For(language)), new Choice(CashBoxKind.Bank, CashBoxesText.KindBank.For(language))],
            box?.Kind ?? CashBoxKind.Cash);
        var section = Forms.Pick(AccountingUiText.Section, AccountingUi.SectionChoices(sections, AccountingSetupText.NoSection, language, box?.SectionId), box?.SectionId);
        var holder = Forms.Pick(
            AccountingSetupText.Holder,
            FinanceUi.StaffChoices(staff, box?.HolderId).Prepend(new Choice(null, AccountingSetupText.Nobody.For(language))), box?.HolderId);
        await SaveAsync(
            box is null ? AccountingSetupText.AddBox : AccountingSetupText.EditBox, box?.NameEn, box?.NameAr, box?.IsActive,
            [Forms.Columns(kind.Field, section.Field), holder.Field],
            async (en, ar, active) =>
            {
                var request = new SaveCashBoxRequest(en, ar, Forms.Selected<CashBoxKind>(kind.Box), FinanceUi.SelectedId(section.Box), FinanceUi.SelectedId(holder.Box), active);
                return box is null
                    ? await Context.Api.CreateCashBoxAsync(request).ConfigureAwait(true)
                    : await Context.Api.UpdateCashBoxAsync(box.Id, request).ConfigureAwait(true);
            }).ConfigureAwait(true);
    }

    private Task EditSectionAsync(SectionDto? section)
    {
        var language = Context.Language;
        var warehouse = Forms.Pick(
            AccountingSetupText.SectionWarehouse,
            warehouses.Where(w => w.IsActive || w.Id == section?.WarehouseId).OrderBy(w => w.SortOrder).ThenBy(w => w.Id)
                .Select(w => new Choice(w.Id, HrFormat.Name(w.NameEn, w.NameAr, language)))
                .Prepend(new Choice(null, AccountingSetupText.NoWarehouse.For(language))),
            section?.WarehouseId);
        var order = section?.SortOrder ?? sections.Select(s => s.SortOrder).DefaultIfEmpty(0).Max() + 1;
        return SaveAsync(
            section is null ? AccountingSetupText.AddSection : AccountingSetupText.EditSection, section?.NameEn, section?.NameAr, section?.IsActive, [warehouse.Field],
            async (en, ar, active) =>
            {
                var request = new SaveSectionRequest(en, ar, FinanceUi.SelectedId(warehouse.Box), order, active);
                return section is null
                    ? await Context.Api.CreateSectionAsync(request).ConfigureAwait(true)
                    : await Context.Api.UpdateSectionAsync(section.Id, request).ConfigureAwait(true);
            });
    }

    private Task EditWarehouseAsync(WarehouseDto? warehouse)
    {
        var main = Forms.Check(AccountingSetupText.IsMain, warehouse?.IsMain ?? false);
        main.IsEnabled = warehouse is not { IsMain: true }; // another one is marked instead: there is always one main warehouse
        var order = warehouse?.SortOrder ?? warehouses.Select(w => w.SortOrder).DefaultIfEmpty(0).Max() + 1;
        return SaveAsync(
            warehouse is null ? AccountingSetupText.AddWarehouse : AccountingSetupText.EditWarehouse, warehouse?.NameEn, warehouse?.NameAr, warehouse?.IsActive, [main],
            async (en, ar, active) =>
            {
                var request = new SaveWarehouseRequest(en, ar, main.IsChecked == true, order, active);
                return warehouse is null
                    ? await Context.Api.CreateWarehouseAsync(request).ConfigureAwait(true)
                    : await Context.Api.UpdateWarehouseAsync(warehouse.Id, request).ConfigureAwait(true);
            });
    }

    /// <summary>Where the money of a non-cash method goes: a bank box.</summary>
    private async Task EditMethodAsync(PaymentMethodDto method)
    {
        var language = Context.Language;
        var banks = boxes.Where(b => b.Kind == CashBoxKind.Bank).ToList();
        var box = Forms.Pick(AccountingUiText.Box, AccountingUi.BoxChoices(banks, language), method.CashBoxId ?? AccountingIds.BankBox);
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = FinanceUi.Both(l => AccountingSetupText.EditMethod.Format(l, HrFormat.Name(method.NameEn, method.NameAr, l))),
            Content = box.Field,
            PrimaryText = CommonText.Save,
            OnPrimary = async () =>
            {
                var request = new SavePaymentMethodRequest(method.NameEn, method.NameAr, method.SortOrder, method.IsActive, FinanceUi.SelectedId(box.Box));
                return await SavedAsync(async () => await Context.Api.UpdatePaymentMethodAsync(method.Id, request).ConfigureAwait(true)).ConfigureAwait(true);
            },
        }).ConfigureAwait(true);
    }

    /// <summary>The form the sections, boxes and warehouses share: the two names, their own fields, active.</summary>
    private async Task SaveAsync(LocalText title, string? nameEn, string? nameAr, bool? isActive, UIElement[] fields, Func<string, string, bool, Task<object>> save)
    {
        var language = Context.Language;
        var ar = Forms.Text(ExpensesText.NameAr, nameAr, maxLength: 60);
        ar.Box.FlowDirection = FlowDirection.RightToLeft;
        var en = Forms.Text(ExpensesText.NameEn, nameEn, leftToRight: true, maxLength: 60);
        var active = Forms.Check(AccountingUiText.ActiveCheck, isActive ?? true);
        active.Visibility = isActive is null ? Visibility.Collapsed : Visibility.Visible;
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = title,
            Content = Forms.Stack([Forms.Columns(ar.Field, en.Field), .. fields, active]),
            PrimaryText = CommonText.Save,
            Width = 580,
            OnPrimary = async () =>
            {
                var names = AccountingForms.Names(en.Box.Text, ar.Box.Text);
                en.Field.Error = names.EnError?.For(language);
                ar.Field.Error = names.ArError?.For(language);
                return names is { En: { } english, Ar: { } arabic }
                       && await SavedAsync(() => save(english, arabic, active.IsChecked == true)).ConfigureAwait(true);
            },
        }).ConfigureAwait(true);
    }

    private async Task<bool> SavedAsync(Func<Task<object>> save)
    {
        if (await AccountingUi.TryAsync(this, save).ConfigureAwait(true) is null)
        {
            return false;
        }

        Context.Ui.Toast(AdminText.Saved);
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

        return true;
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (!ready)
        {
            return;
        }

        tab = ReferenceEquals(sender, SectionsTab) ? SetupTab.Sections
            : ReferenceEquals(sender, WarehousesTab) ? SetupTab.Warehouses
            : ReferenceEquals(sender, MethodsTab) ? SetupTab.Methods
            : SetupTab.Boxes;
        Render();
    }

    private async void OnAddClick(object sender, RoutedEventArgs e) => await EditAsync(null).ConfigureAwait(true);

    private async void OnEditClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SetupRow row })
        {
            await EditAsync(row.Item).ConfigureAwait(true);
        }
    }

    private async void OnGridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (RowsGrid.SelectedItem is SetupRow { EditVisibility: Visibility.Visible } row)
        {
            await EditAsync(row.Item).ConfigureAwait(true);
        }
    }

    public sealed record SetupRow(object Item, string Name, string OtherName, string Detail, string Status, PillTone Tone, Visibility EditVisibility);
}
