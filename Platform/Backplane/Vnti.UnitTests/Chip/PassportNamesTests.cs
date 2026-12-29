using Vnti.Infra.Security.Chip;

namespace Vnti.UnitTests.Chip;

/// <summary>ADR-083: one typed name against the parts the passport shows. Synthetic names only.</summary>
public sealed class PassportNamesTests
{
    private static MrzHolder Holder(string names, bool full = false) => new(names, full, "900101", "UTO");

    [Theory]
    [InlineData("Anna Maria Eriksson", "ANNA MARIA|ERIKSSON")]
    [InlineData("ERIKSSON ANNA MARIA", "ANNA MARIA|ERIKSSON")]
    [InlineData("Eriksson Anna", null)]
    [InlineData("Anna Eriksson Maria", null)]
    [InlineData("", null)]
    public void The_passport_divides_the_name_whichever_part_was_typed_first(string typed, string? expected)
    {
        var fit = PassportNames.Fit(Holder("ERIKSSON<<ANNA<MARIA"), typed);
        Assert.Equal(expected, fit is { } f ? $"{f.GivenNames}|{f.Surname}".ToUpperInvariant() : null);
    }

    [Theory]
    [InlineData("Juan de la Cruz Santos", "DE<LA<CRUZ<SANTOS<<JUAN", "Juan|de la Cruz Santos")]
    [InlineData("José Müller-Straße", "MUELLER<STRASSE<<JOSE", "José|Müller-Straße")]
    [InlineData("Sukarno", "SUKARNO", "|Sukarno")]
    public void Names_of_several_words_and_a_single_name_are_divided(string typed, string printed, string expected)
    {
        var fit = PassportNames.Fit(Holder(printed), typed)!.Value;
        Assert.Equal(expected, $"{fit.GivenNames}|{fit.Surname}");
    }

    /// <summary>Doc 9303 Part 4: 39 characters. Only a field full to the last one may hold a shortened name.</summary>
    [Fact]
    public void A_shortened_name_matches_only_in_a_full_field()
    {
        const string typed = "Nilavadhanananda Chayapa Dejthamrong Krasuang";
        const string shown = "DEJTHAMRONG<KRASUANG<<NILAVADHANANANDA";
        Assert.Null(PassportNames.Fit(Holder(shown), typed));
        Assert.Equal(("Nilavadhanananda Chayapa", "Dejthamrong Krasuang"), PassportNames.Fit(Holder(shown, full: true), typed));
        Assert.Equal(("Nilavadhanananda Chayapa", "Dejthamrong Krasuang"), PassportNames.Fit(Holder("DEJTHAMRONG<K<<NILAVADHANANANDA<CH", full: true), typed));
        Assert.Null(PassportNames.Fit(Holder("DEJTHAMRONG<K<<NILAVADHANANANDA<X", full: true), typed));
        Assert.Empty(MrzHolderCheck.Mismatches(Holder(shown, full: true), "Krasuang", "Nilavadhanananda Chayapa Dejthamrong", new DateOnly(1990, 1, 1), "UTO"));
    }

    [Fact]
    public void A_name_typed_again_keeps_the_division_of_the_passport()
    {
        Assert.Equal(("Anna Maria", "Eriksson"), PassportNames.Split(" Anna  Maria Eriksson "));
        Assert.Equal(("JUAN", "DE LA CRUZ"), PassportNames.Split("Juan de la Cruz", ("JUAN", "DE LA CRUZ")));
        Assert.Equal(("Juan Pedro de la", "Cruz"), PassportNames.Split("Juan Pedro de la Cruz", ("JUAN", "DE LA CRUZ")));
        Assert.Equal((string.Empty, "Sukarno"), PassportNames.Split("Sukarno"));
    }
}
