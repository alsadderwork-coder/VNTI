using Vnti.Infra.Integration;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
namespace Vnti.Infra.Settings;

/// <summary>
/// Settings of a country's traveller home service (ADR-031; the code keeps the "Home" name of its earlier role):
/// its portal, its country (alpha-2) and the nationality code (alpha-3, ICAO Doc 9303) of its own nationals.
/// </summary>
/// <param name="SealedAnswers">ADR-037: destination answers are sealed to each destination node's key, so this service never stores them readable.</param>
public sealed record HomeSettings(Uri TravellerPortalUrl, string Country, string NationalityCode, bool SealedAnswers = false);
