using System.Text.Json;
using Vnti.Core.Domain.Enums;

namespace Vnti.Api.Main.Models.Node;

public sealed record SignInRequest(string Email, string Password);

public sealed record DiscrepancyReviewRequest(bool Establish, string Note);


public sealed record RefreshRequest(string RefreshToken);

public sealed record ProductRequest(string ProductCode, string Name, JsonElement Definition);

public sealed record ProductUpdateRequest(string Name, JsonElement Definition);

public sealed record ReasonRequest(string Reason);

public sealed record PublishRequest(string? ChangeNote);


public sealed record LegalHoldRequest(bool Hold, string Reason);

/// <summary>OP item 7: who takes the case over and why.</summary>
public sealed record ReassignRequest(Guid AccountId, string Reason);

/// <summary>OP item 7: why a supervisor releases another person's claim (not needed for one's own).</summary>
public sealed record ReleaseRequest(string? Reason);

/// <summary>ADR-063: an officer's answer on a trip held for review. False asks the traveller to contact the destination.</summary>
/// <param name="Edited">The person typed something since the last call: the case is worked on now, not only looked at.</param>
public sealed record CaseActivityRequest(bool Edited = false);

/// <param name="ActiveAt">The last activity on the case the page knew of; a later one keeps the case claimed (ADR-097).</param>
public sealed record CaseLeaveRequest(DateTimeOffset ActiveAt);

/// <summary>An information request; without a reply time the country settings' default applies (ADR-039).</summary>
/// <summary>ADR-071: the officer may name documents to upload and a form of Workflow > Forms to fill in.</summary>
public sealed record RfiRequest(string Question, int? RespondWithinDays, IReadOnlyList<Vnti.Core.Services.Catalogue.RequestedDocument>? Documents = null, string? FormCode = null);

public sealed record AdapterDecisionInput(bool Approve, string? Note);

/// <summary>OP items 21 to 23: reason code from the country lookup, optional staff note, optional last day of a suspension.</summary>
public sealed record AuthorisationStatusRequest(AuthorisationStatus Status, string ReasonCode, string? Note = null, DateOnly? SuspendedUntil = null);

/// <summary>OP item 21: an optional note when a pending revocation is withdrawn or declined.</summary>
public sealed record RequestCancelRequest(string? Note = null);

public sealed record VerifierRequest(string ClientId, string Name, string ClaimSet, JsonElement PublicJwk);
