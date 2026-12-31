namespace Vnti.Mrtd;

/// <summary>Why the holder has no chip read, as far as the phone can know.</summary>
public enum ChipProblem
{
    /// <summary>The phone never reached a chip, so the details were not tried.</summary>
    NotFound,

    /// <summary>A chip answered, but it is not that of a passport.</summary>
    NotPassport,

    /// <summary>The chip refused the passport details.</summary>
    Details,

    /// <summary>The contact broke before the chip opened: wrong details or the place of the phone, the phone cannot tell.</summary>
    DetailsOrContact,

    /// <summary>The chip opened, so the details are right; the contact was lost while reading.</summary>
    ContactLost,
}

/// <summary>
/// One try to read a chip: remembers how far it came. A lost contact starts the read again, but what the phone learned
/// before stays true, so a chip that was found is never reported as not found.
/// </summary>
public sealed class ChipAttempt
{
    public ChipReadPhase? Furthest { get; private set; }

    public void Reached(ChipReadPhase phase)
    {
        if (Furthest is null || phase > Furthest)
        {
            Furthest = phase;
        }
    }

    /// <param name="error">What ended the try; null when its time was over.</param>
    public ChipProblem Problem(ChipException? error = null) => (error?.Refusal, Furthest) switch
    {
        (ChipRefusal.Details, _) => ChipProblem.Details,
        (ChipRefusal.NotPassport, _) => ChipProblem.NotPassport,
        (_, null) => ChipProblem.NotFound,
        (_, ChipReadPhase.Open) => ChipProblem.DetailsOrContact,
        _ => ChipProblem.ContactLost,
    };
}
