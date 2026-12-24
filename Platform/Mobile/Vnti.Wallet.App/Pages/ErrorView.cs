using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The error page (FR-APP-067): what happened, and one way on. It takes the place of a page's content and gives it back
/// unchanged, so nothing the traveller typed is lost.
/// </summary>
internal sealed class ErrorView : ContentView
{
    private static readonly BindableProperty CoveredProperty = BindableProperty.CreateAttached("Covered", typeof(View), typeof(ErrorView), null);

    public ErrorView(string title, string reason, string action, Func<Task> retry, (string Text, Action Run)? other = null)
    {
        var button = new Button { Text = action };
        button.Clicked += async (_, _) =>
        {
            button.IsEnabled = false;
            try
            {
                await retry();
            }
            finally
            {
                button.IsEnabled = true;
            }
        };
        var stack = new VerticalStackLayout
        {
            Spacing = 14,
            Padding = new Thickness(28, 32),
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Image { Source = "vnti_mark.png", HeightRequest = 72, WidthRequest = 72, Opacity = 0.9 },
                new Label { Text = title, FontSize = 22, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center }.Themed(Label.TextColorProperty, "OnSurface"),
                new Label { Text = reason, FontSize = 15, HorizontalTextAlignment = TextAlignment.Center }.Themed(Label.TextColorProperty, "Muted"),
                button,
            },
        };
        if (other is { } second)
        {
            var link = new Button { Text = second.Text, Style = Ui.Style("LinkButton"), HorizontalOptions = LayoutOptions.Center };
            link.Clicked += (_, _) => second.Run();
            stack.Children.Add(link);
        }

        Content = new ScrollView { Content = new Grid { Children = { stack } } };
        this.Themed(BackgroundColorProperty, "Background");
        SemanticScreenReader.Announce($"{title}. {reason}");
    }

    public static void Cover(ContentPage page, ErrorView error)
    {
        if (page.Content is not ErrorView)
        {
            page.SetValue(CoveredProperty, page.Content);
        }

        page.Content = error;
    }

    public static void Uncover(ContentPage page)
    {
        if (page.Content is ErrorView && page.GetValue(CoveredProperty) is View content)
        {
            page.Content = content;
            page.ClearValue(CoveredProperty);
        }
    }

    /// <summary>The title and reason for a failure to reach or use a service, or null for a refusal the traveller can act on.</summary>
    public static (string Title, string Reason)? Describe(Exception error) => error switch
    {
        HttpRequestException => ("No connection", "VNTI could not be reached. Check your internet connection and try again."),
        TaskCanceledException { InnerException: TimeoutException } => ("No answer yet", "VNTI took too long to answer. Check your internet connection and try again."),
        HomeException { Status: >= System.Net.HttpStatusCode.InternalServerError } or System.Text.Json.JsonException => ("Something went wrong", "VNTI could not complete this right now. Try again in a few minutes."),
        _ => null,
    };
}
