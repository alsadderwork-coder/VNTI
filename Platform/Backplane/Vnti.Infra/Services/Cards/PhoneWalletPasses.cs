using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Security.Chip;

namespace Vnti.Infra.Services.Cards;

/// <summary>
/// ADR-082: how this service offers the card to Google Wallet: its issuer account and the service account key Google gave for
/// it. The local and demo stacks have neither and send the traveller to the simulator's page instead. With nothing set, the
/// app does not offer it.
/// </summary>
public sealed class PhoneWalletOptions
{
    public const string Section = "PhoneWallet";

    public string? IssuerId { get; set; }

    /// <summary>The JSON key file of the service account, as downloaded from Google Cloud.</summary>
    public string? ServiceAccountKeyPath { get; set; }

    public Uri? SimulatorUrl { get; set; }
}

public sealed record PhoneWalletRequest(bool ConsentGiven, string? Language);

public sealed record PhoneWalletLink(string Url);

/// <summary>What the pass shows. Google receives exactly this.</summary>
public sealed record PhoneWalletCard(string CardNumber, int CardVersion, string HomeCountry, string GivenNames, string Surname, DateTimeOffset ValidUntil, IReadOnlyList<CardPrintDestination> Destinations);

/// <summary>
/// The card as a generic pass of Google Wallet, in a signed "save" link (developers.google.com/wallet/generic/use-cases/jwt).
/// The pass and its class travel in the link, so nothing is created at Google before the traveller accepts it.
/// </summary>
public sealed partial class PhoneWalletPasses
{
    private const string GoogleSaveUrl = "https://pay.google.com/gp/v/save/";
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };
    private readonly TimeProvider _time;
    private readonly string _saveUrl = GoogleSaveUrl;
    private readonly string _issuerId = "simulated";
    private readonly string _account = "simulated";
    private readonly SigningCredentials? _signing;

    public PhoneWalletPasses(PhoneWalletOptions options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        _time = timeProvider;
        if (!string.IsNullOrEmpty(options.IssuerId) && !string.IsNullOrEmpty(options.ServiceAccountKeyPath))
        {
            using var file = JsonDocument.Parse(File.ReadAllText(options.ServiceAccountKeyPath));
            var rsa = RSA.Create();
            rsa.ImportFromPem(file.RootElement.GetProperty("private_key").GetString());
            (_issuerId, _account, _signing) = (options.IssuerId, file.RootElement.GetProperty("client_email").GetString()!, Sign(rsa));
        }
        else if (options.SimulatorUrl is { } simulator)
        {
            (_saveUrl, _signing) = (new Uri(simulator, "google-wallet/save/").ToString(), Sign(RSA.Create(2048)));
        }
    }

    public bool Available => _signing is not null;

    public string Link(PhoneWalletCard card, bool arabic)
    {
        ArgumentNullException.ThrowIfNull(card);
        var classId = $"{_issuerId}.vnti-preclearance-card";
        var countries = string.Join(", ", card.Destinations.Select(d => $"{d.Country} {Day(d.ValidUntil)}"));
        // Google keeps the first pass it sees under an id, so a card with other countries or dates needs another one.
        var content = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{card.GivenNames}|{card.Surname}|{countries}")))[..8];
        var end = new[] { card.Destinations.Max(d => d.ValidUntil), card.ValidUntil }.Min();
        var pass = new Dictionary<string, object>
        {
            ["id"] = $"{_issuerId}.{NotInId().Replace(card.CardNumber, "_")}-{card.CardVersion}-{content}",
            ["classId"] = classId,
            ["state"] = "ACTIVE",
            ["cardTitle"] = Text(arabic ? "بطاقة التخليص المسبق VNTI" : "VNTI Pre-clearance Card", arabic),
            ["header"] = Text(PassportNames.Full(card.GivenNames, card.Surname), arabic),
            ["hexBackgroundColor"] = "#0d2b5e",
            ["validTimeInterval"] = new Dictionary<string, object> { ["end"] = new Dictionary<string, object> { ["date"] = end.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) } },
            ["textModulesData"] = new object[]
            {
                Module("number", arabic ? "رقم البطاقة" : "Card number", card.CardNumber),
                Module("countries", arabic ? "الدول وتاريخ الانتهاء" : "Countries, valid until", countries),
                Module("note", arabic ? "ملاحظة" : "Note", arabic ? "ليست وثيقة سفر. الحالة الحالية في تطبيق VNTI." : "Not a travel document. The current status is in the VNTI app."),
            },
        };
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _account,
            Audience = "google",
            IssuedAt = _time.GetUtcNow().UtcDateTime,
            Claims = new Dictionary<string, object>
            {
                ["typ"] = "savetowallet",
                ["origins"] = Array.Empty<string>(),
                ["payload"] = new Dictionary<string, object> { ["genericClasses"] = new object[] { new Dictionary<string, object> { ["id"] = classId } }, ["genericObjects"] = new object[] { pass } },
            },
            SigningCredentials = _signing ?? throw new InvalidOperationException("The phone wallet is not set up."),
        });
        return _saveUrl + token;
    }

    private static string Day(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static SigningCredentials Sign(RSA key) => new(new RsaSecurityKey(key), SecurityAlgorithms.RsaSha256);

    private static Dictionary<string, object> Text(string value, bool arabic) => new() { ["defaultValue"] = new Dictionary<string, object> { ["language"] = arabic ? "ar" : "en", ["value"] = value } };

    private static Dictionary<string, object> Module(string id, string header, string body) => new() { ["id"] = id, ["header"] = header, ["body"] = body };

    [GeneratedRegex("[^A-Za-z0-9._-]")]
    private static partial Regex NotInId();
}
