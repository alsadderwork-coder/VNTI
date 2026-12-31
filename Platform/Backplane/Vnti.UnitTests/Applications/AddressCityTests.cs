using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Travellers;

namespace Vnti.UnitTests.Applications;

/// <summary>ADR-098: the city of an address comes from the country's own list, or is typed after "My city is not in the list".</summary>
public sealed class AddressCityTests
{
    private static readonly CityV1[] Cities = [new("amman", new() { ["en"] = "Amman", ["ar"] = "\u0639\u0645\u0627\u0646" }), new("irbid", new() { ["en"] = "Irbid" })];

    [Fact]
    public void A_country_without_a_list_takes_the_typed_city() =>
        Assert.Equal(Address("Lyon"), SvcProfile.WithCity(Address("Lyon") with { CityCode = "x", CityNotListed = true }, null, null));

    [Fact]
    public void The_chosen_city_gives_the_name_and_a_typed_name_of_the_list_its_code()
    {
        Assert.Equal(Address("Amman") with { CityCode = "amman" }, SvcProfile.WithCity(Address("wrong") with { CityCode = "amman" }, Cities, null));
        Assert.Equal(Address("Amman") with { CityCode = "amman" }, SvcProfile.WithCity(Address("\u0639\u0645\u0627\u0646"), Cities, null));
        Assert.Equal(Address("Irbid") with { CityCode = "irbid" }, SvcProfile.WithCity(Address("IRBID") with { CityNotListed = true }, Cities, null));
    }

    [Fact]
    public void An_unknown_city_is_refused_unless_it_is_said_to_be_missing_or_was_saved_before()
    {
        Assert.Throws<ServiceProblemException>(() => SvcProfile.WithCity(Address("Nowhere"), Cities, null));
        Assert.Throws<ServiceProblemException>(() => SvcProfile.WithCity(Address("Nowhere") with { CityCode = "zz" }, Cities, null));
        Assert.True(SvcProfile.WithCity(Address("Nowhere") with { CityNotListed = true }, Cities, null).CityNotListed);
        Assert.Equal(Address("Nowhere"), SvcProfile.WithCity(Address("Nowhere"), Cities, Address("Nowhere")));
    }

    private static ContactDetailsV1 Address(string city) => new("1 Sample Street", null, city, null, null, "JOR", "+962790000000");
}
