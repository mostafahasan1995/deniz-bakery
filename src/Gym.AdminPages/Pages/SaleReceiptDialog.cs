using Gym.Admin.Logic;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>A sale's receipt opened from a statement line (A2): the items, who sold them, and what was paid.</summary>
internal static class SaleReceiptDialog
{
    public static async Task OpenAsync(PageView page, long saleId)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (await AccountingUi.TryAsync(page, () => page.Context.Api.GetSaleAsync(saleId)).ConfigureAwait(true) is { } sale)
        {
            await SlipDialog.ShowAsync(page, sale, CollectionsText.SaleReceipt, SlipLayout.Sale).ConfigureAwait(true);
        }
    }
}
