using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Services.Cards;
using Vnti.Wallet.Core.Traveller;

namespace Vnti.UnitTests.Wallet;

/// <summary>ADR-081 and ADR-082: the link that adds the card to Google Wallet, and the country's title in the app.</summary>
public sealed class PhoneWalletTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);

    private static PhoneWalletCard Card(int countries) => new("VNTI-JM-ABCD1234", 1, "JM", "Nadia", "Synthetic", Now.AddYears(3),
        [.. Enumerable.Range(0, countries).Select(i => new CardPrintDestination($"{(char)('A' + i)}X", Now.AddDays(365 + i)))]);

    [Fact]
    public async Task With_a_service_account_the_link_is_signed_for_google_and_stays_within_its_safe_length()
    {
        using var rsa = RSA.Create(2048);
        var file = Path.GetTempFileName();
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(new { client_email = "wallet@synthetic.test", private_key = rsa.ExportPkcs8PrivateKeyPem() }), TestContext.Current.CancellationToken);
        try
        {
            var passes = new PhoneWalletPasses(new PhoneWalletOptions { IssuerId = "3388000000000000000", ServiceAccountKeyPath = file, SimulatorUrl = new Uri("http://localhost:5300") }, TimeProvider.System);
            Assert.True(passes.Available);
            const string save = "https://pay.google.com/gp/v/save/";
            var link = passes.Link(Card(3), arabic: false);
            Assert.StartsWith(save, link, StringComparison.Ordinal);
            Assert.InRange(link.Length - save.Length, 1, 1800);

            var token = await new JsonWebTokenHandler().ValidateTokenAsync(link[save.Length..], new TokenValidationParameters
            {
                ValidIssuer = "wallet@synthetic.test", ValidAudience = "google", IssuerSigningKey = new RsaSecurityKey(rsa), ValidAlgorithms = ["RS256"], RequireExpirationTime = false, ValidateLifetime = false,
            });
            Assert.True(token.IsValid, token.Exception?.Message);
            Assert.Equal("savetowallet", token.Claims["typ"]);
            var pass = ((JsonWebToken)token.SecurityToken).GetPayloadValue<JsonElement>("payload").GetProperty("genericObjects")[0];
            Assert.Equal("3388000000000000000.vnti-preclearance-card", pass.GetProperty("classId").GetString());
            // The pass ends with the last country on it, not with the card.
            Assert.Equal("2027-12-27T08:00:00Z", pass.GetProperty("validTimeInterval").GetProperty("end").GetProperty("date").GetString());
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Another_country_on_the_card_makes_another_pass()
    {
        var passes = new PhoneWalletPasses(new PhoneWalletOptions { SimulatorUrl = new Uri("http://localhost:5300") }, TimeProvider.System);
        string Id(int countries) => new JsonWebToken(passes.Link(Card(countries), arabic: true).Split('/')[^1]).GetPayloadValue<JsonElement>("payload").GetProperty("genericObjects")[0].GetProperty("id").GetString()!;
        Assert.Equal(Id(2), Id(2));
        Assert.NotEqual(Id(2), Id(3));
        Assert.False(new PhoneWalletPasses(new PhoneWalletOptions(), TimeProvider.System).Available);
    }

    [Fact]
    public void Country_title_follows_the_language_and_falls_back_to_vnti()
    {
        Assert.Equal("VNTI", CountryTitle.Of(null, "en"));
        Assert.Equal("Travel Jamaica", CountryTitle.Of(new CountryTitle("Travel Jamaica"), "en"));
        Assert.Equal("VNTI", CountryTitle.Of(new CountryTitle("Travel Jamaica"), "ar"));
    }
}
