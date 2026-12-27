using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using Gym.Cafeteria.Sales;
using Gym.Client;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Cafeteria.Pages;

/// <summary>On whose account a sale goes (A1): one list of the staff and the known people, or a new name typed.</summary>
internal static class OnAccountDialog
{
    /// <param name="amount">The amount due, as text.</param>
    /// <param name="typed">A name already typed (smoke screenshots).</param>
    public static async Task<OnAccountRequest?> AskAsync(PageContext context, string amount, string? typed = null)
    {
        var language = context.Language;
        var choices = new DebtorChoices(
            await ListAsync(() => context.Api.GetColleaguesAsync()).ConfigureAwait(true), await ListAsync(() => context.Api.GetPeopleAsync()).ConfigureAwait(true), language);

        var search = new TextBox { MaxLength = 100, Text = typed ?? "" };
        ThemeAssist.SetPlaceholder(search, CafeteriaStationText.OnAccountSearch.For(language));
        AutomationProperties.SetName(search, CafeteriaStationText.OnAccountSearch.For(language));
        var list = new ListBox { Height = 236, Margin = new Thickness(0, 10, 0, 0), ItemTemplate = Template() };
        AutomationProperties.SetName(list, CafeteriaStationText.OnAccountTitle.For(language));
        var phone = new TextBox { FlowDirection = FlowDirection.LeftToRight, MaxLength = 32 };
        AutomationProperties.SetName(phone, CafeteriaStationText.PersonPhone.For(language));
        var phoneField = new FormField { Label = CafeteriaStationText.PersonPhone.For(language), Content = phone, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
        var error = new TextBlock { Text = CafeteriaStationText.ChooseWho.For(language), Margin = new Thickness(2, 8, 2, 0), Visibility = Visibility.Collapsed };
        error.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Bad");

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
        };
        Fill();

        var content = new StackPanel();
        content.Children.Add(search);
        content.Children.Add(list);
        content.Children.Add(phoneField);
        content.Children.Add(error);
        OnAccountRequest? result = null;
        var message = CafeteriaStationText.OnAccountMessage;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = CafeteriaStationText.OnAccountTitle,
            Message = new LocalText(message.Format(AppLanguage.English, amount), message.Format(AppLanguage.Arabic, amount)),
            Content = content,
            PrimaryText = CafeteriaStationText.WriteOnAccount,
            Tone = DialogTone.Gold,
            Width = 520,
            OnPrimary = () =>
            {
                if (list.SelectedItem is not DebtorChoice choice)
                {
                    error.Visibility = Visibility.Visible;
                    return Task.FromResult(false);
                }

                result = choice.ToRequest(phone.Text);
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
