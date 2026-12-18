namespace Vnti.Core.Services.Identity;

/// <summary>ADR-063 (walkthrough item 15): plain date rules on a traveller's details, shared by the home service and its tests.</summary>
public static class CountryRules
{
    /// <summary>The earliest date of birth the home service accepts.</summary>
    public static readonly DateOnly EarliestDateOfBirth = new(1900, 1, 1);

    /// <summary>Full years of age on <paramref name="day"/>.</summary>
    public static int AgeOn(DateOnly dateOfBirth, DateOnly day)
    {
        var age = day.Year - dateOfBirth.Year;
        return dateOfBirth > day.AddYears(-age) ? age - 1 : age;
    }

    /// <summary>Why a date of birth is not accepted, or null: never in the future and not before 1900.</summary>
    public static string? DateOfBirthProblem(DateOnly dateOfBirth, DateOnly today) =>
        dateOfBirth > today ? "the date of birth cannot be in the future"
        : dateOfBirth < EarliestDateOfBirth ? "the date of birth cannot be before 1900"
        : null;
}
