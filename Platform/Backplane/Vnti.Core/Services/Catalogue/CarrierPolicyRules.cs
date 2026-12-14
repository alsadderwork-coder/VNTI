namespace Vnti.Core.Services.Catalogue;

/// <summary>
/// What a destination may choose as the carrier fallback when its node does not answer (FR-CRE-012).
/// A closed list, so every carrier can implement it; the destination adds instructions and a contact.
/// </summary>
public static class CarrierPolicyRules
{
    /// <summary>Call the destination's operations desk and follow its answer.</summary>
    public const string ContactDestination = "contact-destination";

    /// <summary>Board on the carrier's usual document checks; the border decides on arrival.</summary>
    public const string StandardDocumentChecks = "standard-document-checks";

    /// <summary>Do not board passengers who need this authorisation until the check answers.</summary>
    public const string DoNotBoard = "do-not-board";

    public static readonly IReadOnlyList<string> Fallbacks = [ContactDestination, StandardDocumentChecks, DoNotBoard];

    /// <summary>NFR-AVL-001, the floor for every destination's target.</summary>
    public const decimal MinimumAvailabilityPercent = 99.5m;

    public static void Validate(decimal availabilityTargetPercent, string fallback, string instructions, string contact)
    {
        if (availabilityTargetPercent is < MinimumAvailabilityPercent or > 100m)
        {
            throw ServiceProblemException.Invalid("availability", $"the availability target must be between {MinimumAvailabilityPercent} and 100 percent (NFR-AVL-001)");
        }

        if (!Fallbacks.Contains(fallback))
        {
            throw ServiceProblemException.Invalid("fallback", $"use one of {string.Join(", ", Fallbacks)}");
        }

        if (string.IsNullOrWhiteSpace(instructions) || instructions.Length > 2000)
        {
            throw ServiceProblemException.Invalid("instructions", "instructions of at most 2000 characters are required");
        }

        if (fallback == ContactDestination && string.IsNullOrWhiteSpace(contact))
        {
            throw ServiceProblemException.Invalid("contact", "the contact-destination fallback needs a contact");
        }

        if (contact.Length > 300)
        {
            throw ServiceProblemException.Invalid("contact", "the contact is at most 300 characters");
        }
    }
}
