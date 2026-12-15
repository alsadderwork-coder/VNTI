namespace Vnti.Infra.Services.Home;

/// <summary>
/// Settings of a country's traveller home service (ADR-031; the code keeps the "Home" name of its earlier role):
/// its portal, its country (alpha-2) and the nationality code (alpha-3, ICAO Doc 9303) of its own nationals.
/// </summary>
public sealed record HomeSettings(Uri TravellerPortalUrl, string Country, string NationalityCode);
