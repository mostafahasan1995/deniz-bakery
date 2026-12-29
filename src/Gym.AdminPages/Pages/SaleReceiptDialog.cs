using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Shell;
using Gym.UI.Station;

namespace Gym.Admin.Pages;

/// <summary>A sale's receipt opened from a statement line (A2): the items, who sold them, and what was paid.</summary>
internal static class SaleReceiptDialog
{
    public static async Task OpenAsync(PageView page, long saleId)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (await AccountingUi.TryAsync(page, () => page.Context.Api.GetSaleAsync(saleId)).ConfigureAwait(true) is { } sale)
        {
            await SlipDialog.ShowAsync(
                page, sale, CollectionsText.SaleReceipt, SlipLayout.Sale,
                new SlipAction<ReceiptDto>(InvoiceText.Open, UiIcons.Receipt, _ => true, async s =>
                {
                    await InvoicePaper.ShowAsync(page, s).ConfigureAwait(true);
                    return null;
                })).ConfigureAwait(true);
        }
    }
}
