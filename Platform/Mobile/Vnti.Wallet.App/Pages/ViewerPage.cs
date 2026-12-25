namespace Vnti.Wallet.App.Pages;

/// <summary>Shows a document or photo inside the app, so no copy is handed to another app.</summary>
internal sealed class ViewerPage : ContentPage
{
    private ViewerPage(string name, IEnumerable<byte[]> pictures)
    {
        Title = name;
        ToolbarItems.Add(new ToolbarItem(L.T("ui.close"), null, async () => await Ui.CloseOverAsync(Navigation)));
        var stack = new VerticalStackLayout { Spacing = 12, Padding = 12 };
        foreach (var picture in pictures)
        {
            var image = new Image { Source = ImageSource.FromStream(() => new MemoryStream(picture)), Aspect = Aspect.AspectFit };
            SemanticProperties.SetDescription(image, name);
            stack.Children.Add(image);
        }

        if (stack.Children.Count == 0)
        {
            stack.Children.Add(Ui.Notice(null, L.T("app.viewer.unsupported")));
        }

        Content = new Grid { SafeAreaEdges = SafeAreaEdges.All, Children = { new ScrollView { Content = stack }, Ui.Ribbon() } };
    }

    protected override bool OnBackButtonPressed()
    {
        _ = Ui.CloseOverAsync(Navigation);
        return true;
    }

    public static async Task OpenAsync(Page from, string name, string mediaType, byte[] content)
    {
        IReadOnlyList<byte[]> pictures = mediaType switch
        {
            "image/jpeg" or "image/png" => [content],
#if ANDROID
            "application/pdf" => await Task.Run(() => Droid.PdfPages.Draw(content)),
#endif
            _ => [],
        };
        await Ui.OpenOverAsync(from.Navigation, new ViewerPage(name, pictures));
    }
}
