using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Exchange;

/// <summary>Publishes this country's profile to every member's traveller home service (ADR-028): participation, nationality code, fast-track lanes.</summary>
public sealed class SvcCountryProfile(UnitOfWork unitOfWork, NodeSettings node, IMemberDirectory directory, Settings.CountrySettingsCache settings, TimeProvider timeProvider)
{
    /// <summary>The profile as configured, with the ADR-049 preferences of the settings version in force.</summary>
    public async Task<CountryProfileV1> CurrentAsync(CancellationToken cancellationToken, Settings.CountrySettingsBody? body = null)
    {
        var programme = node.Programme;
        var active = body ?? (await settings.GetAsync(cancellationToken)).Body;
        var applications = active.Applications ?? new Settings.ApplicationPreferences();
        var colours = active.Branding is { } b && (b.Primary ?? b.Accent ?? b.Sidebar) is not null ? new CountryColoursV1(b.Primary, b.Accent, b.Sidebar) : null;
        var title = active.Branding is { } named && (named.Title ?? named.TitleAr) is not null ? new CountryTitleV1(named.Title, named.TitleAr) : null;
        return new CountryProfileV1(node.CountryValue, programme.Participation, programme.NationalityCode, programme.FastTrackLanes, timeProvider.GetUtcNow(), [.. programme.LaneRecognition.Select(c => c.ToUpperInvariant()).Order(StringComparer.Ordinal)],
            applications.AcceptNonMemberNationals, null, applications.ReapplyAfterDays, programme.TravellerPortalUrl,
            applications.AcceptPartiallyVerified, applications.TrustOtherConfirmations,
            applications.MinimumAge, applications.MinimumPassportValidityMonths, applications.ChipPassportRequired, applications.ClearanceWindowHours,
            applications.WithheldDocuments?.Select(b => b.Encoded).Distinct(StringComparer.Ordinal).ToList(), colours, title);
    }

    /// <summary>Sends the profile to every home service; <paramref name="body"/> is a settings version activated in this transaction.</summary>
    public async Task PublishAsync(CancellationToken cancellationToken, Settings.CountrySettingsBody? body = null)
    {
        var profile = await CurrentAsync(cancellationToken, body);
        foreach (var home in directory.HomeServices())
        {
            await unitOfWork.Session.EnqueueAsync(home, MessageTypes.CountryProfile, MessagePurposes.CataloguePublication, $"country-profile:{node.CountryValue}", profile, profile.PublishedAt, cancellationToken);
        }
    }
}
