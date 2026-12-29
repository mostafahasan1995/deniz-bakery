namespace Gym.Contracts;

/// <summary>
/// The gym parts of the copied code that this shop does not use: members, plans, private trainers, check-in, reception.
/// The one place that hides them. The code, the tables, the permission names and their tests stay; the Admin app and the
/// Cashier only ask here before they show something. Nothing is removed from the data.
/// </summary>
public static class ShopParts
{
    /// <summary>
    /// False: the parts below are out of every screen, with their tiles, report lines, settings and sample examples. A
    /// property, not a constant, so the compiler keeps checking the hidden code.
    /// </summary>
    public static bool ShowsGym => false;

    /// <summary>Admin pages of the gym (page ids).</summary>
    public static IReadOnlyList<string> GymPages { get; } = ["members", "unpaid-visits", "plans"];

    /// <summary>Permissions that only open gym parts. They stay in the catalog and in the saved sets, only their rows are hidden.</summary>
    public static IReadOnlyList<string> GymPermissions { get; } =
    [
        PermissionNames.AppReception,
        PermissionNames.CheckIn,
        PermissionNames.MembersView,
        PermissionNames.MembersCreate,
        PermissionNames.MembersRenew,
        PermissionNames.MembersEdit,
        PermissionNames.MembersQr,
        PermissionNames.MembersDelete,
        PermissionNames.PrivateTrainers,
        PermissionNames.ReceptionShift,
        PermissionNames.Plans,
    ];

    /// <summary>Document templates written for members.</summary>
    public static IReadOnlyList<string> GymDocuments { get; } = [DocumentCodes.MemberTerms];

    public static bool ShowsPage(string pageId) => ShowsGym || !GymPages.Contains(pageId, StringComparer.Ordinal);

    public static bool ShowsPermission(string name) => ShowsGym || !GymPermissions.Contains(name, StringComparer.Ordinal);

    public static bool ShowsDocument(string code) => ShowsGym || !GymDocuments.Contains(code, StringComparer.Ordinal);

    // The gym's built-in reception section, its box and the bar's warehouse (the fixed ids of the first migration). A new
    // shop database keeps them inactive, because the data is never removed; they show again when somebody turns them on.

    public static bool ShowsSection(int id, bool isActive) => ShowsGym || isActive || id != 1;

    public static bool ShowsCashBox(int id, bool isActive) => ShowsGym || isActive || id != 2;

    public static bool ShowsWarehouse(int id, bool isActive) => ShowsGym || isActive || id != 2;

    /// <summary>A line of the profit by section: the reception's only when it has figures (they must add up to the total).</summary>
    public static bool ShowsProfitOf(SectionProfitDto section)
    {
        ArgumentNullException.ThrowIfNull(section);
        return ShowsGym || section.SectionId != 1 || section.Revenue != 0 || section.Purchases != 0 || section.Salaries != 0 || section.Expenses != 0
            || section.Refunds != 0 || section.GoodsMoved != 0 || section.CashDifferences != 0;
    }
}
