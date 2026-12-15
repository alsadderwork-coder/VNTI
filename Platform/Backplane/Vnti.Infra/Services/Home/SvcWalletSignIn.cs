using System.Text.Json;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Messaging;
using Vnti.Core.Domain.Travellers;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Audit;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;
using Vnti.Infra.Security;

namespace Vnti.Infra.Services.Home;

public sealed record WalletApproval(string Node, Guid Request, string State, Guid? DraftId);

public sealed record WalletApprovalResult(string Redirect);

/// <summary>Home wallet settings (section "Wallet"): the credential issuer URL of each destination node.</summary>
public sealed class HomeWalletOptions
{
    public Dictionary<string, string> CredentialIssuers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The Home's part of wallet issuance (ADR-027): the traveller approves a wallet's authorisation request at a
/// destination node after signing in here, and asks for the transaction code of a credential offer by e-mail.
/// The Home never issues credentials; it only states who the traveller is at that destination (pairwise subject).
/// </summary>
public sealed class SvcWalletSignIn(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, FieldProtector protector, ISourceAttestations attestations, HomeWalletOptions options, TimeProvider timeProvider)
{
    public const string CallbackPath = "/oid4vci/home-callback";

    /// <summary>Signs the approval for the node and returns where the browser goes next.</summary>
    public async Task<WalletApprovalResult> ApproveAsync(Guid accountId, WalletApproval approval, CancellationToken cancellationToken)
    {
        var node = (approval.Node ?? string.Empty).ToUpperInvariant();
        if (!options.CredentialIssuers.TryGetValue(node, out var configured) || string.IsNullOrEmpty(configured))
        {
            throw ServiceProblemException.Invalid("node", "unknown destination");
        }

        var issuer = configured.TrimEnd('/');

        if (string.IsNullOrEmpty(approval.State) || approval.State.Length > 128)
        {
            throw ServiceProblemException.Invalid("state", "the request's state is required");
        }

        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        if (approval.DraftId is { } draftId)
        {
            var draft = await vault.Session.GetAsync<DestinationDraft>(draftId, cancellationToken);
            if (draft is null || draft.TravellerId != traveller.Id || draft.Destination != node || draft.Status != DraftStatus.Granted)
            {
                throw ServiceProblemException.NotFound("granted application");
            }
        }

        var subject = await SubjectMappings.GetOrCreateAsync(vault.Session, traveller.Id, node, cancellationToken);
        var body = JsonSerializer.SerializeToElement(new WalletSignInV1(subject.SubjectId, approval.State, approval.DraftId, timeProvider.GetUtcNow()));
        var assertion = attestations.Sign(Deployments.Node(node), approval.Request, body);
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "wallet.request-approved", AuditOutcomes.Succeeded, node, TargetType: "WalletAuthorization", TargetId: approval.Request.ToString()), cancellationToken);
        return new WalletApprovalResult($"{issuer}{CallbackPath}?request={approval.Request:N}&assertion={Uri.EscapeDataString(assertion)}");
    }

    /// <summary>E-mails the transaction code of the application's current credential offer to the traveller.</summary>
    public async Task SendTxCodeAsync(Guid accountId, Guid draftId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var draft = await vault.Session.GetAsync<DestinationDraft>(draftId, cancellationToken);
        if (draft is null || draft.TravellerId != traveller.Id)
        {
            throw ServiceProblemException.NotFound("application");
        }

        if (draft.WalletOffer is null || draft.WalletTxCodeProtected is null)
        {
            throw ServiceProblemException.Conflict("no-offer", "this application has no credential offer");
        }

        var (subject, text) = TravellerNotices.WalletCode(traveller.PreferredLanguage, protector.Unprotect(draft.WalletTxCodeProtected), draft.ApplicationNumber ?? draft.Destination);
        await vault.Session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, draft.Id.ToString(), new NotifyTravellerV1(traveller.AccountId, subject, text), timeProvider.GetUtcNow(), cancellationToken);
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "wallet.tx-code-sent", AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString()), cancellationToken);
    }
}
