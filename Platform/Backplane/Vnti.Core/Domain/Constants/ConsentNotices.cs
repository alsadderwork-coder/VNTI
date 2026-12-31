using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Constants;

/// <summary>
/// Versions of the consent wording shown to travellers (FR-AUD-005). A new version is added when the wording
/// changes, so each consent record shows which text was agreed to.
/// </summary>
public static class ConsentNotices
{
    /// <summary>Records made before the wording was versioned, and consents given without a traveller-facing text.</summary>
    public const string Unversioned = "unversioned";

    /// <summary>
    /// Submission consent stating that the registering country's service sees the applications (ADR-037, 15 December 2026)
    /// and, since OP item 16 (19 December 2026), the status of the traveller's trip clearances.
    /// </summary>
    public const string SubmissionHomeVisibility = "submission-2026-12-19";

    /// <summary>ADR-076 (23 December 2026): the text above, and that the passport photo and the live selfie go to each chosen country's officers.</summary>
    public const string SubmissionPhotos = "submission-2026-12-23";

    /// <summary>ADR-095 (30 December 2026): the text above, and that the home country's risk level goes to each chosen country with its approval.</summary>
    public const string SubmissionHomeAssessment = "submission-2026-12-30";

    /// <summary>ADR-097 (31 December 2026): the text above, and that one's own country receives the employment, the address and the phone with its approval.</summary>
    public const string SubmissionHomeDetails = "submission-2026-12-31";

    /// <summary>ADR-098 (31 December 2026): one short line for the terms and the sharing; what is shared stands in the terms, whose version the record keeps.</summary>
    public const string SubmissionWithTerms = "submission-2026-12-31-terms";

    /// <summary>The text shown today.</summary>
    public const string Submission = SubmissionWithTerms;
}
