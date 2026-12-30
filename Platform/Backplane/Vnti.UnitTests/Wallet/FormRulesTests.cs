using Vnti.Core.Domain.Enums;
using Vnti.Infra.Security;
using Vnti.Wallet.Core.Forms;
using Vnti.Wallet.Core.Texts;

namespace Vnti.UnitTests.Wallet;

/// <summary>What the app checks before it calls a service (FR-APP-064, FR-APP-066).</summary>
public class FormRulesTests
{
    private static readonly FieldRules Rules = new(TextCatalogue.For("en"));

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
        Assert.Equal(accepted, Rules.Email(value) is null);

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
        Assert.Equal(accepted, Rules.NewPassword(password) is null);
    }

    [Fact]
    public void A_password_has_at_most_128_characters()
    {
        var longest = "Aa1!" + new string('x', 124);
        Assert.Null(Rules.NewPassword(longest));
        Assert.Null(PasswordHasher.CheckPolicy(longest, AccountKind.Traveller));
        Assert.NotNull(Rules.NewPassword(longest + "x"));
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
        Assert.Null(Rules.Confirmation("same", "same"));
        Assert.NotNull(Rules.Confirmation("Same", "same"));
        Assert.NotNull(Rules.Confirmation("", "same"));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("30", true)]
    [InlineData("0", false)]
    [InlineData("-3", false)]
    [InlineData("2.5", false)]
    [InlineData("91", false)]
    [InlineData("", false)]
    public void A_stay_is_a_whole_number_of_days(string value, bool accepted) =>
        Assert.Equal(accepted, Rules.WholeNumber(value, 1, 90) is null);

    [Theory]
    [InlineData("AB12", true)]
    [InlineData(" AB12 ", true)]
    [InlineData("AB1", false)]
    [InlineData("", false)]
    public void A_permit_number_has_4_to_30_characters(string value, bool accepted) =>
        Assert.Equal(accepted, Rules.PermitNumber(value) is null);

    [Theory]
    [InlineData("ab 123-45", "AB12345")]
    [InlineData(null, "")]
    public void A_passport_number_has_letters_and_digits_only(string? typed, string kept) =>
        Assert.Equal(kept, FieldRules.DocumentNumber(typed));

    [Theory]
    [InlineData("Zoë Anne O'Neill-Smith", true)]
    [InlineData("لينا الاختبار", true)]
    [InlineData(" ", false)]
    [InlineData("Rana 2", false)]
    [InlineData("---", false)]
    public void The_name_as_in_the_passport_has_letters_and_no_digits(string typed, bool right) =>
        Assert.Equal(right, new FieldRules(TextCatalogue.For("en")).PassportName(typed) is null);

    [Fact]
    public void A_rule_speaks_the_readers_language() =>
        Assert.Equal(TextCatalogue.For("ar").T("app.rule.required"), new FieldRules(TextCatalogue.For("ar")).Filled(""));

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
