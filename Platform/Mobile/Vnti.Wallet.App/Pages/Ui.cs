using Microsoft.Maui.Controls.Shapes;
using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Pages;

/// <summary>Small layout helpers shared by the pages (code-only UI, no XAML).</summary>
internal static class Ui
{
    public static Style? Caption => Application.Current?.Resources.TryGetValue("Caption", out var style) == true ? style as Style : null;

    public static Label Heading(string text) => new() { Text = text, FontSize = 20, FontAttributes = FontAttributes.Bold };

    public static Label Note(string text) => new() { Text = text, Style = Caption };

    public static Border Card(params IView[] children)
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return new Border { Padding = 14, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Content = stack };
    }

    public static ScrollView Page(params IView[] children)
    {
        var stack = new VerticalStackLayout { Padding = 20, Spacing = 14 };
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return new ScrollView { Content = stack };
    }

    public static Entry Field(string placeholder, string? text = null, Keyboard? keyboard = null) =>
        new() { Placeholder = placeholder, Text = text, Keyboard = keyboard ?? Keyboard.Default };

    /// <summary>Runs an action with the button disabled, and shows a failure as an alert in the traveller's words.</summary>
    public static async Task RunAsync(Page page, Button? button, Func<Task> action)
    {
        if (button is not null)
        {
            button.IsEnabled = false;
        }

        try
        {
            await action();
        }
        catch (HomeException e)
        {
            await page.DisplayAlertAsync("Not completed", e.Message, "OK");
        }
        catch (WalletException e)
        {
            await page.DisplayAlertAsync("Not completed", $"{e.Message} ({e.Code})", "OK");
        }
        catch (Vnti.Mrtd.ChipException e)
        {
            await page.DisplayAlertAsync("Passport chip", e.Message, "OK");
        }
        catch (HttpRequestException)
        {
            await page.DisplayAlertAsync("No connection", "VNTI could not be reached. Check the connection and try again.", "OK");
        }
        catch (TaskCanceledException)
        {
        }
        finally
        {
            if (button is not null)
            {
                button.IsEnabled = true;
            }
        }
    }
}
