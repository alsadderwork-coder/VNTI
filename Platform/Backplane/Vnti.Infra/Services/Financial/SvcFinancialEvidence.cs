using System.Security.Cryptography;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Financial;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Integration;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;
using Vnti.Infra.Storage;

namespace Vnti.Infra.Services.Financial;

public sealed record FinancialUpload(string FileName, string MediaType, string ContentBase64);

public sealed record OpenBankingInput(string BankId);

public sealed record FinancialDocumentView(
    Guid Id,
    string Method,
    string FileName,
    FinancialDocumentStatus Status,
    string? DocumentClass,
    IReadOnlyList<FinancialIssue> Issues,
    FinancialAssertionsV1? Assertions,
    DateTimeOffset UploadedAt,
    string? MediaType = null);

/// <summary>
/// The traveller's financial evidence (FR-FIN): upload (PDF, JPEG, PNG; FR-FIN-004) or an authorised
/// open-banking read (FR-FIN-016), extraction by the provider port, validation and assertions by
/// VNTI (<see cref="FinancialAnalysis"/>). The file stays encrypted in the vault; destinations get
/// only the assertion groups their product is authorised to receive (FR-FIN-015).
/// </summary>
public sealed class SvcFinancialEvidence(
    UnitOfWork vault,
    SvcAudit vaultAudit,
    SvcProfile profiles,
    FieldProtector protector,
    IFinancialEvidenceProvider provider,
    TimeProvider timeProvider,
    DocumentContent documents)
{
    public const int MaxBytes = 5 * 1024 * 1024;

    private static readonly Dictionary<string, byte[][]> Signatures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = ["%PDF-"u8.ToArray()],
        ["image/jpeg"] = [[0xFF, 0xD8, 0xFF]],
        ["image/png"] = [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]],
    };

    public async Task<IReadOnlyList<FinancialDocumentView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var rows = await vault.Session.Query<FinancialDocument>()
            .Where(f => f.TravellerId == traveller.Id && f.Status != FinancialDocumentStatus.Deleted)
            .OrderByDescending(f => f.UploadedAt).ToListAsync(cancellationToken);
        return rows.Select(ToView).ToList();
    }

    public async Task<FinancialDocumentView> UploadAsync(Guid accountId, FinancialUpload upload, CancellationToken cancellationToken)
    {
        byte[] content;
        try
        {
            content = Convert.FromBase64String(upload.ContentBase64 ?? string.Empty);
        }
        catch (FormatException)
        {
            throw ServiceProblemException.Invalid("content", "base64 content expected");
        }

        if (content.Length is 0 or > MaxBytes)
        {
            throw ServiceProblemException.Invalid("content", $"the file must be between 1 byte and {MaxBytes / (1024 * 1024)} MB");
        }

        // FR-FIN-004: PDF (including scanned PDF), JPEG and PNG only, checked by content, not by name.
        if (!Signatures.TryGetValue(upload.MediaType ?? string.Empty, out var signatures) || !signatures.Any(sig => content.AsSpan().StartsWith(sig)))
        {
            throw ServiceProblemException.Invalid("mediaType", "upload a PDF, JPEG or PNG file");
        }

        var fileName = Path.GetFileName(upload.FileName ?? "document");
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var hash = Convert.ToHexString(SHA256.HashData(content));
        var session = vault.Session;
        var duplicate = await session.Query<FinancialDocument>().AnyAsync(f => f.ContentHash == hash && f.TravellerId != traveller.Id, cancellationToken);

        var document = FinancialDocument.Create(Guid.CreateVersion7(), traveller.Id, FinancialMethods.Ocr, fileName, upload.MediaType!.ToLowerInvariant(), content.Length, hash, timeProvider.GetUtcNow());
        await documents.SetAsync(document, DocumentContent.FinancialDocuments, protector.Protect(Convert.ToBase64String(content)), cancellationToken);
        document.Provider = SimulatorName;
        FinancialExtraction extraction;
        try
        {
            extraction = await provider.AnalyseDocumentAsync(traveller.Id.ToString("N"), fileName, document.MediaType, content, cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            await vaultAudit.AppendAsync(new AuditEntry(accountId.ToString(), "financial.provider-unavailable", AuditOutcomes.Failed, TargetType: nameof(FinancialDocument), Reason: "document intelligence"), cancellationToken);
            throw new ServiceProblemException(ProblemKind.Unavailable, "financial-unavailable", "document analysis is unavailable right now; please try again later");
        }

        return await StoreAsync(accountId, document, extraction, duplicate, cancellationToken);
    }

    /// <summary>FR-FIN-016: an authorised bank connection, preferred over OCR where available. The consent reference stands for the bank's own authorisation flow.</summary>
    public async Task<FinancialDocumentView> ConnectOpenBankingAsync(Guid accountId, OpenBankingInput input, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.BankId))
        {
            throw ServiceProblemException.Invalid("bankId", "choose a bank");
        }

        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var consentReference = $"obc-{Guid.NewGuid():N}";
        var document = FinancialDocument.Create(Guid.CreateVersion7(), traveller.Id, FinancialMethods.OpenBanking, $"open-banking:{input.BankId}", "application/json", 0, consentReference, timeProvider.GetUtcNow());
        document.Provider = SimulatorName;
        FinancialExtraction extraction;
        try
        {
            extraction = await provider.ReadOpenBankingAsync(traveller.Id.ToString("N"), input.BankId, consentReference, cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            await vaultAudit.AppendAsync(new AuditEntry(accountId.ToString(), "financial.provider-unavailable", AuditOutcomes.Failed, TargetType: nameof(FinancialDocument), Reason: "open banking"), cancellationToken);
            throw new ServiceProblemException(ProblemKind.Unavailable, "financial-unavailable", "the bank connection is unavailable right now; please try again later");
        }

        return await StoreAsync(accountId, document, extraction, false, cancellationToken);
    }

    /// <summary>The traveller's own financial document, to look at it again without downloading it (Ahmad 23 December 2026).</summary>
    public async Task<(string FileName, string MediaType, byte[] Content)> OpenAsync(Guid accountId, Guid id, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var document = await vault.Session.GetAsync<FinancialDocument>(id, cancellationToken);
        if (document is null || document.TravellerId != traveller.Id || document.Status == FinancialDocumentStatus.Deleted || await documents.GetAsync(document, cancellationToken) is not { } content)
        {
            throw ServiceProblemException.NotFound("financial document");
        }

        return (document.FileName, document.MediaType, Convert.FromBase64String(protector.Unprotect(content)));
    }

    public async Task DeleteAsync(Guid accountId, Guid id, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var document = await vault.Session.GetAsync<FinancialDocument>(id, cancellationToken);
        if (document is null || document.TravellerId != traveller.Id || document.Status == FinancialDocumentStatus.Deleted)
        {
            throw ServiceProblemException.NotFound("financial document");
        }

        document.Status = FinancialDocumentStatus.Deleted;
        await documents.RemoveAsync(document, cancellationToken);
        document.ExtractionProtected = null;
        document.AssertionsProtected = null;
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "financial.deleted", AuditOutcomes.Succeeded, TargetType: nameof(FinancialDocument), TargetId: id.ToString()), cancellationToken);
    }

    /// <summary>The latest analysed evidence of a traveller, for a submission package; null when there is none.</summary>
    public async Task<FinancialAssertionsV1?> LatestAssertionsAsync(Guid travellerId, CancellationToken cancellationToken)
    {
        var latest = await vault.Session.Query<FinancialDocument>()
            .Where(f => f.TravellerId == travellerId && f.Status == FinancialDocumentStatus.Analysed)
            .OrderByDescending(f => f.AnalysedAt).FirstOrDefaultAsync(cancellationToken);
        return latest?.AssertionsProtected is { } protectedJson ? JsonSerializer.Deserialize<FinancialAssertionsV1>(protector.Unprotect(protectedJson), ProductJson) : null;
    }

    private const string SimulatorName = "simulator-financial";

    private static readonly JsonSerializerOptions ProductJson = new(JsonSerializerDefaults.Web);

    private async Task<FinancialDocumentView> StoreAsync(Guid accountId, FinancialDocument document, FinancialExtraction extraction, bool duplicate, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var result = FinancialAnalysis.Analyse(extraction, now, duplicate);
        document.Provider = extraction.Provider;
        document.DocumentClass = extraction.DocumentClass;
        document.ExtractionProtected = protector.Protect(JsonSerializer.Serialize(extraction, ProductJson));
        document.IssuesJson = JsonSerializer.Serialize(result.Issues, ProductJson);
        document.AssertionsProtected = protector.Protect(JsonSerializer.Serialize(result.Assertions, ProductJson));
        document.Status = FinancialDocumentStatus.Analysed;
        document.AnalysedAt = now;
        var session = vault.Session;
        await session.SaveAsync(document, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "financial.analysed", AuditOutcomes.Succeeded, TargetType: nameof(FinancialDocument), TargetId: document.Id.ToString(), Reason: $"{document.Method} {extraction.DocumentClass}; issues: {string.Join(",", result.Assertions.Issues ?? [])}"), cancellationToken);
        return ToView(document);
    }

    private FinancialDocumentView ToView(FinancialDocument d) => new(
        d.Id,
        d.Method,
        d.FileName,
        d.Status,
        d.DocumentClass,
        d.IssuesJson is null ? [] : JsonSerializer.Deserialize<List<FinancialIssue>>(d.IssuesJson, ProductJson) ?? [],
        d.AssertionsProtected is null ? null : JsonSerializer.Deserialize<FinancialAssertionsV1>(protector.Unprotect(d.AssertionsProtected), ProductJson),
        d.UploadedAt,
        d.MediaType);
}
