using Vnti.Infra.Security.Chip;
using Xunit;

namespace Vnti.UnitTests.Chip;

/// <summary>ADR-063 (walkthrough item 6): typed details compared with the MRZ (Doc 9303 specimen data, synthetic).</summary>
public sealed class MrzHolderTests
{
    // Doc 9303 Part 4 specimen (Utopia), and a German-style "D" state code.
    private const string Specimen = "P<UTOERIKSSON<<ANNA<MARIA<<<<<<<<<<<<<<<<<<<L898902C36UTO7408122F1204159ZE184226B<<<<<10";
    private const string German = "P<D<<MUSTERMANN<<ERIKA<<<<<<<<<<<<<<<<<<<<<<C01X00T478D<<6408125F2702283<<<<<<<<<<<<<<<4";

    [Fact]
    public void The_specimen_matches_its_own_details()
    {
        var holder = MrzHolderCheck.Read(Specimen)!;
        Assert.Equal("UTO", holder.Nationality);
        Assert.Empty(MrzHolderCheck.Mismatches(holder, "Eriksson", "Anna Maria", new DateOnly(1974, 8, 12), "UTO"));
    }

    [Fact]
    public void Each_differing_part_is_named()
    {
        var holder = MrzHolderCheck.Read(Specimen)!;
        Assert.Equal(["givenNames", "dateOfBirth", "nationality"], MrzHolderCheck.Mismatches(holder, "Eriksson", "Anna", new DateOnly(1974, 8, 13), "SWE"));
        Assert.Equal(["surname"], MrzHolderCheck.Mismatches(holder, "Erikson", "Anna Maria", new DateOnly(1974, 8, 12), "UTO"));
    }

    [Fact]
    public void Germany_D_is_DEU_and_diacritics_and_apostrophes_follow_doc_9303()
    {
        var holder = MrzHolderCheck.Read(German)!;
        Assert.Equal("DEU", holder.Nationality);
        Assert.Empty(MrzHolderCheck.Mismatches(holder, "Mustermann", "Erika", new DateOnly(1964, 8, 12), "DEU"));
        Assert.Equal("OBRIEN<ANNE<MARIE", MrzHolderCheck.ToMrz("O'Brien Anne-Marie"));
        Assert.Equal("MULLER", MrzHolderCheck.ToMrz("Müller"));
        Assert.Equal("MUELLER", MrzHolderCheck.ToMrz("Müller", expanded: true));
        // Either transliteration is accepted.
        var mueller = new MrzHolder("MUELLER<<JOSE", false, "800101", "DEU");
        Assert.Empty(MrzHolderCheck.Mismatches(mueller, "Müller", "José", new DateOnly(1980, 1, 1), "DEU"));
    }

    [Fact]
    public void A_full_name_field_may_truncate_the_typed_name()
    {
        var truncated = new MrzHolder("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEF<<GHIJKL", true, "800101", "JOR");
        Assert.Empty(MrzHolderCheck.Mismatches(truncated, "AbcdefghijklmnopqrstuvwxyzAbcdef", "Ghijklmnop", new DateOnly(1980, 1, 1), "JOR"));
    }
}
