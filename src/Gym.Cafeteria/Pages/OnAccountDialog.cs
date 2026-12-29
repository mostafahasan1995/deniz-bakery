using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using Gym.Cafeteria.Sales;
using Gym.Client;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Cafeteria.Pages;

/// <summary>On whose account a sale goes (A1): one list of the staff and the known people, or a new name typed.</summary>
internal static class OnAccountDialog
{
    /// <param name="amount">The amount due for someone chosen: a trader (true) buys at the wholesale prices.</param>
    /// <param name="typed">A name already typed, and what he pays now (smoke screenshots).</param>
    /// <returns>Who, and the part he pays now (null: nothing).</returns>
    public static async Task<(OnAccountRequest Who, decimal? PaidNow)?> AskAsync(PageContext context, Func<bool, PaymentAmount> amount, string? typed = null, string? paying = null)
    {
        var language = context.Language;
        var choices = new DebtorChoices(
            await ListAsync(() => context.Api.GetColleaguesAsync()).ConfigureAwait(true), await ListAsync(() => context.Api.GetPeopleAsync()).ConfigureAwait(true), language);

        var search = new TextBox { MaxLength = 100, Text = typed ?? "" };
        ThemeAssist.SetPlaceholder(search, CafeteriaStationText.OnAccountSearch.For(language));
        AutomationProperties.SetName(search, CafeteriaStationText.OnAccountSearch.For(language));
        var list = new ListBox { Height = 190, Margin = new Thickness(0, 10, 0, 0), ItemTemplate = Template() };
        AutomationProperties.SetName(list, CafeteriaStationText.OnAccountTitle.For(language));
        var phone = new TextBox { FlowDirection = FlowDirection.LeftToRight, MaxLength = 32 };
        AutomationProperties.SetName(phone, CafeteriaStationText.PersonPhone.For(language));
        var phoneField = new FormField { Label = CafeteriaStationText.PersonPhone.For(language), Content = phone, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
        var error = new TextBlock { Text = CafeteriaStationText.ChooseWho.For(language), Margin = new Thickness(2, 8, 2, 0), Visibility = Visibility.Collapsed };
        error.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Bad");

        // Deniz: what he owes for this sale (wholesale prices for a trader), and the part he pays now, into the till's box.
        var due = amount(false);
        var total = new TextBlock { FontSize = 20, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        total.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Gold");
        var wholesale = new TextBlock { Text = CafeteriaStationText.WholesalePrices.For(language), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 0) };
        wholesale.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        var now = new TextBox { FlowDirection = FlowDirection.LeftToRight, MaxLength = 15, Text = paying ?? "" };
        AutomationProperties.SetName(now, CafeteriaStationText.PaysNow.For(language));
        var nowField = new FormField { Label = CafeteriaStationText.PaysNow.For(language), Content = now };
        var rest = new TextBlock { FontSize = 13, Margin = new Thickness(0, 4, 0, 0) };
        rest.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextSecondary");

        // Empty: nothing now. Null: not an amount, or more than the sale.
        decimal? Now() => now.Text.Trim().Length == 0 ? 0 : Money.Parse(due.Currency, now.Text) is { } typedNow && typedNow <= due.Amount ? typedNow : null;

        void Show()
        {
            var trader = list.SelectedItem is DebtorChoice { IsTrader: true };
            due = amount(trader);
            total.Text = BidiText.FixNumbers(CafeteriaStationText.SaleAmount.Format(language, Money.Format(due.Currency, due.Amount, language)), language);
            wholesale.Visibility = trader ? Visibility.Visible : Visibility.Collapsed;
            nowField.Error = null;
            rest.Text = BidiText.FixNumbers(CafeteriaStationText.RestOnAccount.Format(language, Money.Format(due.Currency, due.Amount - (Now() ?? 0), language)), language);
        }

        now.TextChanged += (_, _) => Show();

        void Fill()
        {
            var found = choices.Filter(search.Text);
            list.ItemsSource = found;
            list.SelectedIndex = found.Count == 1 ? 0 : -1;
        }

        search.TextChanged += (_, _) => Fill();
        list.SelectionChanged += (_, _) =>
        {
            phoneField.Visibility = list.SelectedItem is DebtorChoice { IsNew: true } ? Visibility.Visible : Visibility.Collapsed;
            error.Visibility = Visibility.Collapsed;
            Show();
        };
        Fill();
        Show();

        var money = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        money.ColumnDefinitions.Add(new ColumnDefinition());
        money.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        money.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        var figures = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { total, wholesale, rest } };
        Grid.SetColumn(nowField, 2);
        money.Children.Add(figures);
        money.Children.Add(nowField);

        var content = new StackPanel();
        content.Children.Add(search);
        content.Children.Add(list);
        content.Children.Add(phoneField);
        content.Children.Add(error);
        content.Children.Add(money);
        (OnAccountRequest, decimal?)? result = null;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = CafeteriaStationText.OnAccountTitle,
            Content = content,
            PrimaryText = CafeteriaStationText.WriteOnAccount,
            Tone = DialogTone.Gold,
            Width = 560,
            OnPrimary = () =>
            {
                if (list.SelectedItem is not DebtorChoice choice)
                {
                    error.Visibility = Visibility.Visible;
                    return Task.FromResult(false);
                }

                if (Now() is not { } paid)
                {
                    nowField.Error = CafeteriaStationText.PaysNowWrong.For(language);
                    now.Focus();
                    return Task.FromResult(false);
                }

                result = (choice.ToRequest(phone.Text), paid > 0 ? paid : null);
                return Task.FromResult(true);
            },
        }).ConfigureAwait(true);
        return result;
    }

    private static async Task<IReadOnlyList<T>> ListAsync<T>(Func<Task<IReadOnlyList<T>>> read)
    {
        try
        {
            return await read().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GymApiException or HttpRequestException or TaskCanceledException)
        {
            return []; // a new name can still be typed
        }
    }

    /// <summary>The name, and "Staff" or the phone at the other end.</summary>
    private static DataTemplate Template() => (DataTemplate)XamlReader.Parse(
        """
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
            <DockPanel MinHeight="30">
                <TextBlock DockPanel.Dock="Right" Text="{Binding Detail}" Style="{DynamicResource Text.Caption}" VerticalAlignment="Center" Margin="10,0,0,0" />
                <TextBlock Text="{Binding Title}" Style="{DynamicResource Text.Strong}" FontSize="15" VerticalAlignment="Center" TextTrimming="CharacterEllipsis" />
            </DockPanel>
        </DataTemplate>
        """);
}
