using Vnti.Core.Domain.Enums;
using Vnti.Infra.Security;
using Vnti.Wallet.Core.Forms;

namespace Vnti.UnitTests.Wallet;

/// <summary>What the app checks before it calls a service (FR-APP-064, FR-APP-066).</summary>
public class FormRulesTests
{
    [Theory]
    [InlineData("name@example.com", true)]
    [InlineData("  name@example.com ", true)]
    [InlineData("name@mail.example.com", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("name", false)]
    [InlineData("@example.com", false)]
    [InlineData("name@example", false)]
    [InlineData("name@.com", false)]
    [InlineData("name@example.", false)]
    [InlineData("na me@example.com", false)]
    [InlineData("a@b@example.com", false)]
    public void An_email_needs_a_name_and_a_domain(string? value, bool accepted) =>
        Assert.Equal(accepted, FieldRules.Email(value) is null);

    [Theory]
    [InlineData("", false)]
    [InlineData("Abcde1!", false)]
    [InlineData("Abcdef1!", true)]
    [InlineData("abcdef1!", false)]
    [InlineData("ABCDEF1!", false)]
    [InlineData("Abcdefg!", false)]
    [InlineData("Abcdefg1", false)]
    [InlineData("Abcdef 1", false)]
    [InlineData("a long sentence without the four kinds", false)]
    public void The_password_rule_is_the_home_services_rule_for_travellers(string password, bool accepted)
    {
        Assert.Equal(accepted, PasswordHasher.CheckPolicy(password, AccountKind.Traveller) is null);
        Assert.Equal(accepted, FieldRules.NewPassword(password) is null);
    }

    [Fact]
    public void A_password_has_at_most_128_characters()
    {
        var longest = "Aa1!" + new string('x', 124);
        Assert.Null(FieldRules.NewPassword(longest));
        Assert.Null(PasswordHasher.CheckPolicy(longest, AccountKind.Traveller));
        Assert.NotNull(FieldRules.NewPassword(longest + "x"));
        Assert.NotNull(PasswordHasher.CheckPolicy(longest + "x", AccountKind.Traveller));
    }

    [Theory]
    [InlineData(AccountKind.Officer)]
    [InlineData(AccountKind.Platform)]
    public void Staff_passwords_keep_15_characters_and_need_no_kinds(AccountKind kind)
    {
        Assert.NotNull(PasswordHasher.CheckPolicy("Abcdef1!", kind));
        Assert.NotNull(PasswordHasher.CheckPolicy(new string('x', 14), kind));
        Assert.Null(PasswordHasher.CheckPolicy(new string('x', 15), kind));
    }

    [Fact]
    public void The_confirmation_must_equal_the_password()
    {
        Assert.Null(FieldRules.Confirmation("same", "same"));
        Assert.NotNull(FieldRules.Confirmation("Same", "same"));
        Assert.NotNull(FieldRules.Confirmation("", "same"));
    }

    [Theory]
    [InlineData("JOR", true)]
    [InlineData("jor", true)]
    [InlineData("D", false)]
    [InlineData("JO", false)]
    [InlineData("J1R", false)]
    [InlineData("", false)]
    public void A_country_code_is_as_printed_in_the_passport(string value, bool accepted) =>
        Assert.Equal(accepted, FieldRules.CountryCode(value, "Enter the country.") is null);

    [Theory]
    [InlineData("1", true)]
    [InlineData("30", true)]
    [InlineData("0", false)]
    [InlineData("-3", false)]
    [InlineData("2.5", false)]
    [InlineData("", false)]
    public void A_stay_is_a_whole_number_of_days(string value, bool accepted) =>
        Assert.Equal(accepted, FieldRules.WholeNumber(value, 1, "Enter the length of stay.") is null);

    [Theory]
    [InlineData("2027-03-25", true)]
    [InlineData("", true)]
    [InlineData("25-03-2027", false)]
    [InlineData("2027-02-30", false)]
    public void A_typed_date_is_year_month_day(string value, bool accepted) =>
        Assert.Equal(accepted, FieldRules.Date(value) is null);

    [Fact]
    public void Nothing_continues_before_a_nationality_is_chosen()
    {
        Assert.False(NationalityChoice.None.IsComplete);
        Assert.Null(NationalityChoice.None.HomeCountry);
    }

    [Fact]
    public void A_member_countrys_citizen_keeps_the_profile_at_home()
    {
        var choice = NationalityChoice.Of("JO");
        Assert.True(choice.IsComplete);
        Assert.False(choice.AsksWhereToApply);
        Assert.Equal("JO", choice.HomeCountry);
    }

    [Fact]
    public void Another_country_also_needs_the_country_applied_to()
    {
        var choice = NationalityChoice.Of(NationalityChoice.Other);
        Assert.True(choice.AsksWhereToApply);
        Assert.False(choice.IsComplete);

        choice = choice with { ApplyingTo = "TT" };
        Assert.True(choice.IsComplete);
        Assert.Equal("TT", choice.HomeCountry);
        Assert.False(NationalityChoice.Of(NationalityChoice.Other).IsComplete);
    }
}
