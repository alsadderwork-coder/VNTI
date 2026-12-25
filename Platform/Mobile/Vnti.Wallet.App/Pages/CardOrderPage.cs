namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The order of the printed card (ADR-082), with the address it is delivered to. The profile's address is only the starting
/// point: it stays as it is.
/// </summary>
public sealed class CardOrderPage : ContentPage
{
    public CardOrderPage(HomeApi api, ProfileView profile, bool again)
    {
        Title = L.T("card.order.title");
        var address = new AddressFields(profile, required: true);
        var problem = Accounts.Problem();
        var order = new Button { Text = L.T("card.order.submit") };
        order.Clicked += async (_, _) => await Ui.RunAsync(this, order, async () =>
        {
            problem.Show(null);
            if (!await FormField.CheckAsync(address.All))
            {
                return;
            }

            try
            {
                await api.OrderCardAsync(address.Value, CancellationToken.None);
            }
            catch (HomeException e) when (e.IsRefusal)
            {
                problem.Show(Accounts.Sentence(e.Message));
                return;
            }

            await Navigation.PopAsync();
            Ui.Toast(L.T("card.order.done"));
        });
        List<IView> children = [Ui.Heading(L.T("card.order.title")), Ui.Note(L.T("card.order.lead"))];
        if (again)
        {
            children.Add(Ui.Notice(null, L.T("card.order.again")));
        }

        children.Add(Ui.Card([Ui.SectionTitle(L.T("card.order.address")), Ui.Note(L.T("card.order.addressLead")), .. address.All, problem, order]));
        Content = Ui.Page([.. children]);
    }
}
