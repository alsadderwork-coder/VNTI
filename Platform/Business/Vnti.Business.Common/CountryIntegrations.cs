using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Vnti.Business.Common;

public static class CountryIntegrations
{
    /// <summary>Applies the project of <paramref name="country"/>, if there is one. Returns whether a project was found.</summary>
    public static bool Apply(
        IEnumerable<ICountryIntegrations> projects,
        IServiceCollection services,
        IConfiguration configuration,
        string country,
        CountryDeployment deployment,
        Func<string, Func<IServiceProvider, DelegatingHandler>> monitor)
    {
        ArgumentNullException.ThrowIfNull(projects);
        var matches = projects.Where(p => string.Equals(p.Country, country, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count > 1)
        {
            throw new InvalidOperationException($"More than one integration project for country '{country}'.");
        }

        if (matches.Count == 0)
        {
            return false;
        }

        matches[0].Register(new CountryIntegrationBuilder(services, configuration, country.ToUpperInvariant(), deployment, monitor));
        return true;
    }
}
