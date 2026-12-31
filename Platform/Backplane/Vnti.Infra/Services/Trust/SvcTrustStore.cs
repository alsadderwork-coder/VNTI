using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Integration;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security.Chip;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Trust;

public sealed record TrustAnchorView(
    Guid Id,
    string IssuingCountry,
    string Subject,
    string Thumbprint,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    string Source,
    TrustAnchorStatus Status,
    string ImportedBy,
    DateTimeOffset ImportedAt,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? CrlThisUpdate,
    DateTimeOffset? CrlNextUpdate,
    int RevokedCount);

/// <summary>
/// The Home CSCA trust store (FR-ID-016). A person with the permission imports a CSCA certificate with its source and it
/// is in use at once (Ahmad 31 December 2026, ADR-097); the other holders of the permission are told. Only what a
/// scheduled pull found waits until one person activates it, because nobody looked at it.
/// CRLs are accepted only when they verify against the CSCA. Every change is audited.
/// </summary>
public sealed class SvcTrustStore(UnitOfWork home, SvcAudit audit, HomeSettings settings, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<TrustAnchorView>> ListAsync(CancellationToken cancellationToken) =>
        (await home.Session.Query<TrustAnchor>().OrderBy(a => a.IssuingCountry).ThenByDescending(a => a.ImportedAt).ToListAsync(cancellationToken))
        .Select(ToView).ToList();

    /// <summary>What the certificate says, for the person to compare before it is used. Nothing is stored.</summary>
    public async Task<TrustAnchorView> CheckAsync(string issuingCountry, string certificateBase64, string source, string actor, CancellationToken cancellationToken) =>
        ToView(await ReadAsync(issuingCountry, certificateBase64, source, actor, cancellationToken));

    public async Task<TrustAnchorView> ImportAsync(string issuingCountry, string certificateBase64, string source, string actor, CancellationToken cancellationToken, bool tellOthers = true)
    {
        var session = home.Session;
        var anchor = await ReadAsync(issuingCountry, certificateBase64, source, actor, cancellationToken);
        anchor.Activate(actor, anchor.ImportedAt);
        await session.SaveAsync(anchor, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "trust-store.csca-imported", AuditOutcomes.Succeeded, TargetType: nameof(TrustAnchor), TargetId: anchor.Id.ToString(), Reason: $"{anchor.IssuingCountry} {anchor.Thumbprint} from {anchor.Source}; in use"), cancellationToken);
        if (tellOthers)
        {
            await TellOthersAsync(home, settings, "added", actor, anchor.Id, 1, [anchor.IssuingCountry], anchor.ImportedAt, cancellationToken);
        }

        return ToView(anchor);
    }

    /// <summary>The staff accounts live in the country's node, so the node tells them.</summary>
    internal static async Task TellOthersAsync(UnitOfWork home, HomeSettings settings, string change, string actor, Guid subject, int certificates, IReadOnlyList<string> issuers, DateTimeOffset now, CancellationToken cancellationToken) =>
        await home.Session.EnqueueAsync(Deployments.Node(settings.Country), MessageTypes.TrustStoreChanged, MessagePurposes.TrustStoreMaintenance, subject.ToString(),
            new TrustStoreChangedV1(change, actor, certificates, issuers, now), now, cancellationToken);

    private async Task<TrustAnchor> ReadAsync(string issuingCountry, string certificateBase64, string source, string actor, CancellationToken cancellationToken)
    {
        var country = issuingCountry.Trim().ToUpperInvariant();
        if (country.Length != 3 || !country.All(char.IsAsciiLetterUpper))
        {
            throw ServiceProblemException.Invalid("issuingCountry", "use the ICAO Doc 9303 three-letter code");
        }

        if (string.IsNullOrWhiteSpace(source))
        {
            throw ServiceProblemException.Invalid("source", "record where the certificate came from (government, PKD, Master List)");
        }

        using var certificate = ParseCertificate(certificateBase64);
        var basic = certificate.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault();
        if (basic is not { CertificateAuthority: true })
        {
            throw ServiceProblemException.Invalid("certificate", "a CSCA certificate must be a CA certificate");
        }

        var thumbprint = PassiveAuthenticator.Thumbprint(certificate);
        if (await home.Session.Query<TrustAnchor>().AnyAsync(a => a.Thumbprint == thumbprint, cancellationToken))
        {
            throw ServiceProblemException.Conflict("duplicate", "this certificate is already in the trust store");
        }

        return TrustAnchor.Create(
            Guid.CreateVersion7(), country, certificate.Subject, thumbprint, Convert.ToBase64String(certificate.RawData),
            new DateTimeOffset(certificate.NotBefore.ToUniversalTime()), new DateTimeOffset(certificate.NotAfter.ToUniversalTime()),
            source.Trim(), actor, timeProvider.GetUtcNow());
    }

    /// <summary>Puts a waiting certificate in use: any holder of the permission, whoever imported it.</summary>
    public async Task<TrustAnchorView> ApproveAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var anchor = await GetAsync(id, cancellationToken);
        if (anchor.Status != TrustAnchorStatus.PendingApproval)
        {
            throw ServiceProblemException.Conflict("state", $"the anchor is {anchor.Status}");
        }

        anchor.Activate(actor, timeProvider.GetUtcNow());
        await audit.AppendAsync(home.Session, new AuditEntry(actor, "trust-store.csca-approved", AuditOutcomes.Succeeded, TargetType: nameof(TrustAnchor), TargetId: id.ToString(), Reason: anchor.Thumbprint), cancellationToken);
        return ToView(anchor);
    }

    public async Task<TrustAnchorView> WithdrawAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        var anchor = await GetAsync(id, cancellationToken);
        if (anchor.Status == TrustAnchorStatus.Withdrawn)
        {
            throw ServiceProblemException.Conflict("state", "already withdrawn");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason", "give a reason");
        }

        anchor.Status = TrustAnchorStatus.Withdrawn;
        anchor.WithdrawnBy = actor;
        anchor.WithdrawnAt = timeProvider.GetUtcNow();
        await audit.AppendAsync(home.Session, new AuditEntry(actor, "trust-store.csca-withdrawn", AuditOutcomes.Succeeded, TargetType: nameof(TrustAnchor), TargetId: id.ToString(), Reason: reason.Trim()), cancellationToken);
        return ToView(anchor);
    }

    public async Task<TrustAnchorView> ImportCrlAsync(Guid id, string crlBase64, string actor, CancellationToken cancellationToken)
    {
        var anchor = await GetAsync(id, cancellationToken);
        if (anchor.Status == TrustAnchorStatus.Withdrawn)
        {
            throw ServiceProblemException.Conflict("state", "the anchor is withdrawn");
        }

        byte[] der;
        try
        {
            der = Convert.FromBase64String(crlBase64);
        }
        catch (FormatException)
        {
            throw ServiceProblemException.Invalid("crl", "base64 DER expected");
        }

        using var csca = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(anchor.Certificate));
        CrlContent content;
        try
        {
            content = CrlReader.ReadAndVerify(der, csca);
        }
        catch (CryptographicException exception)
        {
            await audit.AppendAsync(new AuditEntry(actor, "trust-store.crl-imported", AuditOutcomes.Failed, TargetType: nameof(TrustAnchor), TargetId: id.ToString(), Reason: exception.Message), cancellationToken);
            throw ServiceProblemException.Invalid("crl", exception.Message);
        }

        if (anchor.CrlThisUpdate is { } current && content.ThisUpdate < current)
        {
            throw ServiceProblemException.Conflict("stale", "this CRL is older than the one held");
        }

        anchor.Crl = crlBase64;
        anchor.CrlThisUpdate = content.ThisUpdate;
        anchor.CrlNextUpdate = content.NextUpdate;
        anchor.RevokedSerials = string.Join(',', content.RevokedSerials);
        anchor.CrlImportedBy = actor;
        anchor.CrlImportedAt = timeProvider.GetUtcNow();
        await audit.AppendAsync(home.Session, new AuditEntry(actor, "trust-store.crl-imported", AuditOutcomes.Succeeded, TargetType: nameof(TrustAnchor), TargetId: id.ToString(), Reason: $"{content.RevokedSerials.Count} revoked, next update {content.NextUpdate:O}"), cancellationToken);
        return ToView(anchor);
    }

    /// <summary>Active anchors for an issuing state, as Passive Authentication input.</summary>
    public async Task<IReadOnlyList<ChipTrustAnchorV1>> ActiveForAsync(string issuingCountry, CancellationToken cancellationToken) =>
        (await home.Session.Query<TrustAnchor>().Where(a => a.IssuingCountry == issuingCountry && a.Status == TrustAnchorStatus.Active).ToListAsync(cancellationToken))
        .Select(a => new ChipTrustAnchorV1(a.IssuingCountry, a.Thumbprint, a.Certificate, a.Crl)).ToList();

    private async Task<TrustAnchor> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await home.Session.GetAsync<TrustAnchor>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("trust anchor");

    private static X509Certificate2 ParseCertificate(string base64)
    {
        try
        {
            return X509CertificateLoader.LoadCertificate(Convert.FromBase64String(base64));
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            throw ServiceProblemException.Invalid("certificate", "base64 DER X.509 certificate expected");
        }
    }

    private static TrustAnchorView ToView(TrustAnchor a) => new(
        a.Id, a.IssuingCountry, a.Subject, a.Thumbprint, a.NotBefore, a.NotAfter, a.Source, a.Status, a.ImportedBy, a.ImportedAt,
        a.ApprovedBy, a.ApprovedAt, a.CrlThisUpdate, a.CrlNextUpdate,
        string.IsNullOrEmpty(a.RevokedSerials) ? 0 : a.RevokedSerials.Split(',').Length);
}
