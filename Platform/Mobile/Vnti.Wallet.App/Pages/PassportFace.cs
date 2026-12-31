using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The photo the selfie is compared with (ADR-083): from the passport's chip, as this phone keeps it, or the face the home
/// country's service found on the picture of the page. Nothing shows when there is none to show.
/// </summary>
internal sealed class PassportFace : VerticalStackLayout
{
    public PassportFace(HomeApi api, DocumentView passport)
    {
        Spacing = 6;
        IsVisible = false;
        var photo = new Image { HeightRequest = 170, Aspect = Aspect.AspectFit };
        SemanticProperties.SetDescription(photo, L.T("profile.photos.passport"));
        Children.Add(new Label { Text = L.T("profile.passport.portrait"), FontAttributes = FontAttributes.Bold });
        Children.Add(photo);
        Children.Add(Ui.Note(passport.WithoutChip ? L.T("profile.passport.portraitHelp") : string.Empty));
        _ = ShowAsync();

        async Task ShowAsync()
        {
            if (await ReadAsync(api, passport) is { } face)
            {
                photo.Source = ImageSource.FromStream(() => new MemoryStream(face));
                IsVisible = true;
            }
        }
    }

    /// <summary>The photo, or null when there is none to show.</summary>
    public static async Task<byte[]?> ReadAsync(HomeApi api, DocumentView passport)
    {
        if (!passport.WithoutChip)
        {
            return await ChipPortrait.RecallAsync() is { } dg2 && Lds.Dg2Face(Convert.FromBase64String(dg2)) is { MediaType: "image/jpeg" } face ? face.Image : null;
        }

        if (!passport.HasPagePicture)
        {
            return null;
        }

        try
        {
            return await api.PagePortraitAsync(passport.Id, CancellationToken.None);
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException)
        {
            // A country without the face service: the traveller sees the picture of the page instead.
            return null;
        }
    }
}
