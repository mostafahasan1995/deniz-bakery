using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gym.Client;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI.Shell;

namespace Gym.UI.Station;

/// <summary>The texts of the full-page invoice (docs/PLAN.md "Selling (Deniz)").</summary>
public static class InvoiceText
{
    public static LocalText Title { get; } = new("Invoice", "فاتورة");

    /// <summary>The button.</summary>
    public static LocalText Open { get; } = new("Invoice A4", "فاتورة A4");

    /// <summary>0 = the sale's number.</summary>
    public static LocalText Number { get; } = new("Invoice {0}", "فاتورة رقم {0}");

    public static LocalText Buyer { get; } = new("Customer: {0}", "الزبون: {0}");

    public static LocalText Phone { get; } = new("Phone: {0}", "الهاتف: {0}");

    public static LocalText Item { get; } = new("Item", "الصنف");

    public static LocalText Count { get; } = new("Quantity", "العدد");

    public static LocalText Price { get; } = new("Price", "السعر");

    public static LocalText LineTotal { get; } = new("Total", "المجموع");

    public static LocalText Total { get; } = new("Invoice total", "مجموع الفاتورة");

    public static LocalText Due { get; } = new("In the currency of the account", "بعملة الحساب");

    public static LocalText Paid { get; } = new("Paid", "المدفوع");

    public static LocalText Rest { get; } = new("Rest of this invoice", "الباقي من هذه الفاتورة");

    public static LocalText Before { get; } = new("Balance before this invoice", "الرصيد قبل هذه الفاتورة");

    public static LocalText After { get; } = new("Balance after this invoice", "الرصيد بعد هذه الفاتورة");

    /// <summary>The account can only be read on the server.</summary>
    public static LocalText NoBalance { get; } = new("Without the balance: the server is not reached now.", "بدون الرصيد: لا يوجد اتصال بالسيرفر الآن.");

    /// <summary>0 = page, 1 = pages.</summary>
    public static LocalText Page { get; } = new("Page {0} of {1}", "صفحة {0} من {1}");

    public static LocalText Print { get; } = new("Print", "طباعة");

    public static LocalText Pdf { get; } = new("To save a PDF choose the printer \"Microsoft Print to PDF\".", "لحفظ PDF اختر الطابعة Microsoft Print to PDF.");

    /// <summary>0 = the reason.</summary>
    public static LocalText Failed { get; } = new("The invoice was not printed: {0}", "لم تُطبع الفاتورة: {0}");
}

/// <summary>
/// A sale as an A4 invoice: the shop's letterhead, the number and the day, the buyer, the lines, the total, what he paid and
/// his balance. Long ones go on to the next page. The preview on screen shows the same pages the printer gets.
/// </summary>
public static class InvoicePaper
{
    private static readonly Size A4 = new(210 / 25.4 * 96, 297 / 25.4 * 96);
    private static readonly Brush Ink = Frozen(0x1B, 0x1B, 0x1B);
    private static readonly Brush Grey = Frozen(0x5F, 0x5F, 0x5F);
    private static readonly Brush Shade = Frozen(0xF1, 0xEF, 0xEA);
    private static readonly Brush Rule = Frozen(0xC9, 0xC5, 0xBC);

    /// <summary>Opens the invoice of a sale: its pages on screen, and Print. Printed again any time, always with the same figures.</summary>
    public static async Task ShowAsync(PageView page, ReceiptDto sale)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(sale);
        var context = page.Context;
        var language = context.Language;
        var shop = new DocumentSettingsDto(null);
        SaleInvoiceDto? invoice = null;
        try
        {
            shop = await context.Api.GetDocumentSettingsAsync().ConfigureAwait(true);
            invoice = await context.Api.GetSaleInvoiceAsync(sale.Id).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GymApiException or HttpRequestException or TaskCanceledException)
        {
            // Without the server the invoice prints without the balance.
        }

        invoice ??= new SaleInvoiceDto(sale, null, sale.IsOnAccount ? sale.PaidNow ?? 0 : sale.PaidAmount);
        var pages = new StackPanel();
        foreach (var image in Render(Build(page, shop, invoice, language), language))
        {
            var sheet = new Border { Child = new Image { Source = image, Stretch = Stretch.Uniform }, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12), FlowDirection = FlowDirection.LeftToRight };
            sheet.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            pages.Children.Add(sheet);
        }

        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = InvoiceText.Title,
            Message = sale.IsOnAccount && invoice.After is null ? InvoiceText.NoBalance : InvoiceText.Pdf,
            Content = pages,
            PrimaryText = InvoiceText.Print,
            SecondaryText = CommonText.Close,
            Width = 760,
            OnPrimary = () =>
            {
                Print(page, shop, invoice);
                return Task.FromResult(false); // stays open: the person closes it
            },
        }).ConfigureAwait(true);
    }

    private static void Print(PageView page, DocumentSettingsDto shop, SaleInvoiceDto invoice)
    {
        var context = page.Context;
        if (context.IsSample)
        {
            return; // no printer in CI
        }

        var dialog = new PrintDialog();
        dialog.PrintTicket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4, A4.Width, A4.Height);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            dialog.PrintDocument(
                Paginate(Build(page, shop, invoice, context.Language), context.Language), "Invoice " + invoice.Sale.Number.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is PrintSystemException or InvalidOperationException or IOException)
        {
            context.Ui.Toast(InvoiceText.Failed.Format(context.Language, ex.Message), ToastKind.Error);
        }
    }

    /// <summary>The invoice as a document of A4 pages.</summary>
    internal static FlowDocument Build(FrameworkElement owner, DocumentSettingsDto shop, SaleInvoiceDto invoice, AppLanguage language)
    {
        var sale = invoice.Sale;
        var body = owner.TryFindResource("Font.Body") as FontFamily ?? new FontFamily("Segoe UI");
        var heading = owner.TryFindResource("Font.Heading") as FontFamily ?? body;
        var flow = new FlowDocument
        {
            FontFamily = body, FontSize = 13, Foreground = Ink, Background = Brushes.White, FlowDirection = language.ToFlowDirection(), Language = language.ToXmlLanguage(),
            TextAlignment = TextAlignment.Left, PageWidth = A4.Width, PageHeight = A4.Height, ColumnWidth = A4.Width, ColumnGap = 0, PagePadding = new Thickness(56, 48, 56, 64),
        };
        NumberSubstitution.SetSubstitution(flow, NumberSubstitutionMethod.European); // 0-9 in both languages, like the screens
        flow.Blocks.Add(new BlockUIContainer(Header(shop, sale, language, body, heading)) { Margin = new Thickness(0, 0, 0, 16) });
        if (sale.DebtorName is { } buyer)
        {
            flow.Blocks.Add(new Paragraph(new Run(InvoiceText.Buyer.Format(language, buyer))) { FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0) });
            if (!string.IsNullOrWhiteSpace(invoice.Phone))
            {
                flow.Blocks.Add(new Paragraph(new Run(InvoiceText.Phone.Format(language, BidiText.Ltr(invoice.Phone)))) { Foreground = Grey, Margin = new Thickness(0, 2, 0, 0) });
            }
        }

        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var width in new[] { 0.5, 3.4, 0.9, 1.6, 1.7 })
        {
            table.Columns.Add(new TableColumn { Width = new GridLength(width, GridUnitType.Star) });
        }

        var rows = new TableRowGroup();
        rows.Rows.Add(Row(["#", InvoiceText.Item.For(language), InvoiceText.Count.For(language), InvoiceText.Price.For(language), InvoiceText.LineTotal.For(language)], header: true));
        for (var i = 0; i < sale.Lines.Count; i++)
        {
            var line = sale.Lines[i];
            rows.Rows.Add(Row(
                [
                    NumberText.Format(i + 1), language == AppLanguage.Arabic ? line.NameAr : line.NameEn, NumberText.Format(line.Quantity),
                    Money.Format(sale.PriceCurrency, line.UnitPrice, language), Money.Format(sale.PriceCurrency, line.LineTotal, language),
                ],
                header: false));
        }

        table.RowGroups.Add(rows);
        flow.Blocks.Add(table);

        var sums = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        Sum(InvoiceText.Total, Money.Format(sale.PriceCurrency, sale.Total, language), strong: true);
        if (sale.Currency != sale.PriceCurrency)
        {
            Sum(InvoiceText.Due, Money.Format(sale.Currency, sale.PaidAmount, language));
        }

        Sum(InvoiceText.Paid, Money.Format(sale.Currency, invoice.Paid, language));
        if (sale.IsOnAccount)
        {
            Sum(InvoiceText.Rest, Money.Format(sale.Currency, sale.PaidAmount - invoice.Paid, language), strong: true);
            if (invoice is { Before: { } before, After: { } after })
            {
                Sum(InvoiceText.Before, Pair(before, sale.Currency, language));
                Sum(InvoiceText.After, Pair(after, sale.Currency, language), strong: true);
            }
        }

        flow.Blocks.Add(new BlockUIContainer(sums)); // one block: the sums never split across two pages
        return flow;

        void Sum(LocalText label, string value, bool strong = false)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Text(label.For(language), body, strong ? 14 : 13, strong ? FontWeights.Bold : FontWeights.Normal, strong ? Ink : Grey));
            var amount = Text(value, strong ? heading : body, strong ? 17 : 13.5, strong ? FontWeights.Bold : FontWeights.SemiBold, Ink);
            Grid.SetColumn(amount, 1);
            row.Children.Add(amount);
            sums.Children.Add(new Border
            {
                Child = row, Width = 380, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(10, 6, 10, 6), Background = strong ? Shade : Brushes.Transparent,
                BorderBrush = Rule, BorderThickness = new Thickness(0, 0, 0, 0.6),
            });
        }
    }

    /// <summary>The pages as pictures for the screen.</summary>
    internal static IReadOnlyList<BitmapSource> Render(FlowDocument flow, AppLanguage language)
    {
        const double Scale = 1.4;
        const int MaxPages = 20;
        var paginator = Paginate(flow, language);
        paginator.ComputePageCount();
        var pages = new List<BitmapSource>();
        for (var i = 0; i < Math.Min(paginator.PageCount, MaxPages); i++)
        {
            using var page = paginator.GetPage(i);
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(A4.Width * Scale), (int)Math.Ceiling(A4.Height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            var sheet = new DrawingVisual();
            using (var context = sheet.RenderOpen())
            {
                context.DrawRectangle(Brushes.White, null, new Rect(A4));
            }

            bitmap.Render(sheet);
            bitmap.Render(page.Visual);
            bitmap.Freeze();
            pages.Add(bitmap);
        }

        return pages;
    }

    private static NumberedPages Paginate(FlowDocument flow, AppLanguage language)
    {
        var inner = ((IDocumentPaginatorSource)flow).DocumentPaginator;
        inner.PageSize = A4;
        return new NumberedPages(inner, language, flow.FontFamily);
    }

    /// <summary>The logo, the shop's name and address; the number and the day at the end.</summary>
    private static Border Header(DocumentSettingsDto shop, ReceiptDto sale, AppLanguage language, FontFamily body, FontFamily heading)
    {
        var grid = new Grid { Width = A4.Width - 112 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (Logo() is { } logo)
        {
            grid.Children.Add(new Image { Source = logo, Width = 64, Height = 64, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 16, 0), FlowDirection = FlowDirection.LeftToRight });
        }

        var name = string.IsNullOrWhiteSpace(shop.GymName) ? GymSettings.DefaultGymName : shop.GymName.Trim();
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(Text(name, heading, 24, FontWeights.Bold, Ink));
        ((TextBlock)titles.Children[0]).HorizontalAlignment = HorizontalAlignment.Left; // beside the logo, whatever its letters are
        var contact = string.Join(" · ", new[] { shop.Address, string.IsNullOrWhiteSpace(shop.Phone) ? null : BidiText.Ltr(shop.Phone) }.Where(t => !string.IsNullOrWhiteSpace(t)));
        if (contact.Length > 0)
        {
            titles.Children.Add(Text(contact, body, 12, FontWeights.Normal, Grey));
        }

        Grid.SetColumn(titles, 1);
        grid.Children.Add(titles);
        var end = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        end.Children.Add(Text(BidiText.FixNumbers(InvoiceText.Number.Format(language, SyncText.ReceiptNumber(sale.Number, sale.LocalNumber, language)), language), heading, 18, FontWeights.Bold, Ink));
        end.Children.Add(Text(BidiText.FixNumbers(DateText.DateAndTime(sale.At, language), language), body, 12, FontWeights.Normal, Grey));
        Grid.SetColumn(end, 2);
        grid.Children.Add(end);
        return new Border { Child = grid, BorderBrush = Ink, BorderThickness = new Thickness(0, 0, 0, 1.6), Padding = new Thickness(0, 0, 0, 12) };
    }

    private static TableRow Row(IReadOnlyList<string> cells, bool header)
    {
        var row = new TableRow { Background = header ? Shade : Brushes.Transparent };
        foreach (var cell in cells)
        {
            row.Cells.Add(new TableCell(new Paragraph(new Run(cell)) { Margin = new Thickness(0), FontWeight = header ? FontWeights.Bold : FontWeights.Normal })
            {
                Padding = new Thickness(7, 7, 7, 7), BorderBrush = Rule, BorderThickness = new Thickness(0, 0, 0, 0.6),
            });
        }

        return row;
    }

    /// <summary>The account in the invoice's currency, and in the other one when there is something in it.</summary>
    private static string Pair(CurrencyAmounts amounts, Currency currency, AppLanguage language)
    {
        var other = currency == Currency.Usd ? Currency.Syp : Currency.Usd;
        var own = Money.Format(currency, amounts.In(currency), language);
        return amounts.In(other) == 0 ? own : own + " · " + Money.Format(other, amounts.In(other), language);
    }

    private static TextBlock Text(string text, FontFamily font, double size, FontWeight weight, Brush brush)
    {
        var block = new TextBlock { FontFamily = font, FontSize = size, FontWeight = weight, Foreground = brush, TextWrapping = TextWrapping.Wrap };
        BidiText.SetText(block, text);
        return block;
    }

    private static ImageSource? Logo()
    {
        try
        {
            return new ResourceDictionary { Source = new Uri("pack://application:,,,/Gym.UI;component/Themes/Logo.Light.xaml", UriKind.Absolute) }["Image.Logo"] as ImageSource;
        }
        catch (Exception ex) when (ex is IOException or System.Windows.Markup.XamlParseException)
        {
            return null; // the invoice prints without the logo rather than not at all
        }
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>The pages with "Page 1 of 2" at the foot when there is more than one.</summary>
    private sealed class NumberedPages(DocumentPaginator inner, AppLanguage language, FontFamily font) : DocumentPaginator
    {
        public override bool IsPageCountValid => inner.IsPageCountValid;

        public override int PageCount => inner.PageCount;

        public override Size PageSize
        {
            get => inner.PageSize;
            set => inner.PageSize = value;
        }

        public override IDocumentPaginatorSource Source => inner.Source;

        public override void ComputePageCount() => inner.ComputePageCount();

        public override DocumentPage GetPage(int pageNumber)
        {
            if (!inner.IsPageCountValid)
            {
                inner.ComputePageCount();
            }

            var page = inner.GetPage(pageNumber);
            if (inner.PageCount < 2)
            {
                return page;
            }

            var root = new ContainerVisual();
            var body = new ContainerVisual();
            body.Children.Add(page.Visual);
            root.Children.Add(body);
            var foot = Text(InvoiceText.Page.Format(language, NumberText.Format(pageNumber + 1), NumberText.Format(inner.PageCount)), font, 11, FontWeights.Normal, Grey);
            foot.TextAlignment = TextAlignment.Center;
            foot.HorizontalAlignment = HorizontalAlignment.Stretch;
            foot.Width = A4.Width;
            foot.Measure(new Size(A4.Width, 24));
            foot.Arrange(new Rect(0, A4.Height - 44, A4.Width, 24));
            root.Children.Add(foot);
            return new DocumentPage(root, PageSize, new Rect(PageSize), new Rect(PageSize));
        }
    }
}
