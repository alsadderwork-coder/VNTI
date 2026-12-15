namespace Vnti.Infra.Services.Hub;

/// <summary>
/// Settings of a country's traveller home service (ADR-031; the code keeps the "Hub" name of its earlier role):
/// its portal, its country (alpha-2) and the nationality code (alpha-3, ICAO Doc 9303) of its own nationals.
/// </summary>
public sealed record HubSettings(Uri TravellerPortalUrl, string Country, string NationalityCode);
