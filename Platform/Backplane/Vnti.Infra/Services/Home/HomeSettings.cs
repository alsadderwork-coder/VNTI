namespace Vnti.Infra.Services.Home;

/// <summary>
/// Settings of a country's traveller home service (ADR-031; the code keeps the "Home" name of its earlier role):
/// its portal, its country (alpha-2) and the nationality code (alpha-3, ICAO Doc 9303) of its own nationals.
/// </summary>
/// <param name="SealedAnswers">ADR-037: destination answers are sealed to each destination node's key, so this service never stores them readable.</param>
public sealed record HomeSettings(Uri TravellerPortalUrl, string Country, string NationalityCode, bool SealedAnswers = false);
