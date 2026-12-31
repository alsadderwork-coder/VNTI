using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Security.Chip;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Trust;

/// <summary>Where the home service may pull PKD material from (ADR-057), from configuration only.</summary>
public sealed class PkdOptions
{
    public const string Section = "TrustStore:Pkd";

    /// <summary>Host names a PKD source may point at. Empty: no source can be saved or pulled.</summary>
    public List<string> AllowedHosts { get; set; } = [];

    /// <summary>Plain http is refused unless set (local and demo stacks only).</summary>
    public bool AllowHttp { get; set; }

    public int MaxMegabytes { get; set; } = 64;

    public int TimeoutSeconds { get; set; } = 60;
}

public sealed record PkdSourceInput(string Name, string Url, IReadOnlyList<string>? Countries, bool Enabled, int PullEveryHours);

public sealed record PkdSourceView(Guid Id, string Name, string Url, IReadOnlyList<string> Countries, bool Enabled, int PullEveryHours, DateTimeOffset? LastPulledAt, bool? LastSucceeded, string? LastResult, string CreatedBy, DateTimeOffset CreatedAt);

public sealed record PkdRunView(Guid Id, Guid? SourceId, string Origin, string Label, string Actor, DateTimeOffset RanAt, bool Succeeded, int Certificates, int Staged, int Duplicates, int Skipped, int CrlsApplied, int CrlsIgnored, string? Signers, string? Problem);

public sealed record PkdOverview(IReadOnlyList<PkdSourceView> Sources, IReadOnlyList<PkdRunView> Runs, IReadOnlyList<string> AllowedHosts, int PendingApproval);

/// <summary>
/// Brings CSCA certificates and CRLs into the trust store from PKD material (ADR-057): pulled from a configured address
/// (by hand or on a schedule) or uploaded as a file. A new CSCA that a person pulled or
/// uploaded is in use at once (ADR-097); one that a scheduled pull found is staged as PendingApproval until one person
/// activates it. The other trust store administrators are told. Known certificates are counted, not changed.
/// A CRL is applied only to the CSCA that signed it and only when it is newer. Every run is recorded and audited.
/// </summary>
public sealed class SvcPkdSync(UnitOfWork home, SvcAudit audit, HomeSettings settings, HttpClient http, PkdOptions options, TimeProvider timeProvider)
{
    public const string ClientName = "pkd-sync";
    public const string ScheduledOrigin = "scheduled";
    public const string ScheduledActor = "pkd-sync (scheduled)";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<PkdOverview> OverviewAsync(CancellationToken cancellationToken)
    {
        var session = home.Session;
        var sources = await session.Query<PkdSource>().OrderBy(s => s.Name).ToListAsync(cancellationToken);
        var runs = await session.Query<PkdImportRun>().OrderByDescending(r => r.RanAt).Take(30).ToListAsync(cancellationToken);
        var pending = await session.Query<TrustAnchor>().CountAsync(a => a.Status == TrustAnchorStatus.PendingApproval, cancellationToken);
        return new PkdOverview(sources.Select(ToView).ToList(), runs.Select(ToView).ToList(), options.AllowedHosts, pending);
    }

    public async Task<PkdSourceView> SaveSourceAsync(Guid? id, PkdSourceInput input, string actor, CancellationToken cancellationToken)
    {
        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 120)
        {
            throw ServiceProblemException.Invalid("name", "give the source a name of up to 120 characters");
        }

        var url = CheckUrl(input.Url);
        if (input.PullEveryHours is < 0 or > 720)
        {
            throw ServiceProblemException.Invalid("pullEveryHours", "between 0 (only by hand) and 720 hours");
        }

        var countries = Countries(input.Countries);
        var session = home.Session;
        var source = id is { } existing
            ? await session.GetAsync<PkdSource>(existing, cancellationToken) ?? throw ServiceProblemException.NotFound("PKD source")
            : PkdSource.Create(Guid.CreateVersion7(), actor, timeProvider.GetUtcNow());
        source.Name = name;
        source.Url = url.ToString();
        source.CountriesJson = JsonSerializer.Serialize(countries, Json);
        source.Enabled = input.Enabled;
        source.PullEveryHours = input.PullEveryHours;
        if (id is null)
        {
            await session.SaveAsync(source, cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(actor, id is null ? "trust-store.pkd-source-added" : "trust-store.pkd-source-changed", AuditOutcomes.Succeeded, TargetType: nameof(PkdSource), TargetId: source.Id.ToString(), Reason: $"{name}: {url}"), cancellationToken);
        return ToView(source);
    }

    public async Task DeleteSourceAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var session = home.Session;
        var source = await session.GetAsync<PkdSource>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("PKD source");
        await session.DeleteAsync(source, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "trust-store.pkd-source-removed", AuditOutcomes.Succeeded, TargetType: nameof(PkdSource), TargetId: id.ToString(), Reason: source.Name), cancellationToken);
    }

    /// <summary>Pulls one source now. A failed download or an unreadable file is recorded on the run, not thrown.</summary>
    public async Task<PkdRunView> PullAsync(Guid id, string actor, CancellationToken cancellationToken) =>
        await PullAsync(await home.Session.GetAsync<PkdSource>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("PKD source"), "pull", actor, cancellationToken);

    /// <summary>Pulls every enabled source whose interval has passed. Returns how many it pulled.</summary>
    public async Task<int> PullDueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var due = (await home.Session.Query<PkdSource>().Where(s => s.Enabled && s.PullEveryHours > 0).ToListAsync(cancellationToken))
            .Where(s => s.LastPulledAt is null || s.LastPulledAt.Value.AddHours(s.PullEveryHours) <= now)
            .ToList();
        foreach (var source in due)
        {
            await PullAsync(source, ScheduledOrigin, ScheduledActor, cancellationToken);
        }

        return due.Count;
    }

    public async Task<PkdRunView> UploadAsync(byte[] file, string fileName, IReadOnlyList<string>? countries, string actor, CancellationToken cancellationToken)
    {
        var label = string.IsNullOrWhiteSpace(fileName) ? "uploaded file" : Path.GetFileName(fileName.Trim());
        if (file.Length == 0)
        {
            throw ServiceProblemException.Invalid("file", "the file is empty");
        }

        if (file.Length > options.MaxMegabytes * 1024L * 1024L)
        {
            throw ServiceProblemException.Invalid("file", $"the file is larger than {options.MaxMegabytes} MB");
        }

        var run = PkdImportRun.Create(Guid.CreateVersion7(), null, "upload", label, actor, timeProvider.GetUtcNow());
        await ImportAsync(file, run, $"PKD upload {label}", Countries(countries), cancellationToken);
        return ToView(run);
    }

    private async Task<PkdRunView> PullAsync(PkdSource source, string origin, string actor, CancellationToken cancellationToken)
    {
        var run = PkdImportRun.Create(Guid.CreateVersion7(), source.Id, origin, source.Name, actor, timeProvider.GetUtcNow());
        byte[]? file = null;
        try
        {
            file = await DownloadAsync(CheckUrl(source.Url), cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidDataException or ServiceProblemException && !cancellationToken.IsCancellationRequested)
        {
            run.Problem = e is TaskCanceledException ? "the source did not answer in time" : e.Message;
        }

        if (file is not null)
        {
            await ImportAsync(file, run, $"PKD source {source.Name} ({source.Url})", JsonSerializer.Deserialize<List<string>>(source.CountriesJson, Json) ?? [], cancellationToken);
        }
        else
        {
            await RecordAsync(run, cancellationToken);
        }

        source.LastPulledAt = run.RanAt;
        source.LastSucceeded = run.Succeeded;
        source.LastResult = Summary(run);
        return ToView(run);
    }

    private async Task<byte[]> DownloadAsync(Uri url, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (response.StatusCode is >= HttpStatusCode.MultipleChoices and < HttpStatusCode.BadRequest)
        {
            throw new InvalidDataException($"the source answered with a redirect (HTTP {(int)response.StatusCode}); give its final address");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"the source answered HTTP {(int)response.StatusCode}");
        }

        var limit = options.MaxMegabytes * 1024L * 1024L;
        if (response.Content.Headers.ContentLength > limit)
        {
            throw new InvalidDataException($"the file is larger than {options.MaxMegabytes} MB");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                throw new InvalidDataException($"the file is larger than {options.MaxMegabytes} MB");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private async Task ImportAsync(byte[] file, PkdImportRun run, string sourceLabel, IReadOnlyList<string> countries, CancellationToken cancellationToken)
    {
        var session = home.Session;
        var anchors = await session.Query<TrustAnchor>().Where(a => a.Status != TrustAnchorStatus.Withdrawn).ToListAsync(cancellationToken);
        var trusted = anchors.Where(a => a.Status == TrustAnchorStatus.Active).Select(a => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(a.Certificate))).ToList();
        PkdFile content;
        try
        {
            content = PkdReader.Read(file, trusted);
        }
        catch (InvalidDataException e)
        {
            run.Problem = e.Message;
            await RecordAsync(run, cancellationToken);
            return;
        }
        finally
        {
            trusted.ForEach(t => t.Dispose());
        }

        var known = (await session.Query<TrustAnchor>().Select(a => a.Thumbprint).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var now = timeProvider.GetUtcNow();
        // Nobody looked at what a scheduled pull brings in, so it waits for one person.
        var waits = run.Origin == ScheduledOrigin;
        var issuers = new SortedSet<string>(StringComparer.Ordinal);
        run.Certificates = content.Certificates.Count;
        foreach (var found in content.Certificates)
        {
            using var certificate = found.Certificate;
            if (!found.IsCa || found.IssuingCountry is null || (countries.Count > 0 && !countries.Contains(found.IssuingCountry)))
            {
                run.Skipped++;
                continue;
            }

            var thumbprint = PkdReader.Thumbprint(certificate);
            if (!known.Add(thumbprint))
            {
                run.Duplicates++;
                continue;
            }

            var anchor = TrustAnchor.Create(
                Guid.CreateVersion7(), found.IssuingCountry, certificate.Subject, thumbprint, Convert.ToBase64String(certificate.RawData),
                new DateTimeOffset(certificate.NotBefore.ToUniversalTime()), new DateTimeOffset(certificate.NotAfter.ToUniversalTime()),
                Truncate($"{sourceLabel}; {found.Origin}", 500), run.Actor, now);
            if (!waits)
            {
                anchor.Activate(run.Actor, now);
            }

            await session.SaveAsync(anchor, cancellationToken);
            issuers.Add(found.IssuingCountry);
            anchors.Add(anchor);
            run.Staged++;
            await audit.AppendAsync(session, new AuditEntry(run.Actor, "trust-store.csca-imported", AuditOutcomes.Succeeded, TargetType: nameof(TrustAnchor), TargetId: anchor.Id.ToString(), Reason: $"{found.IssuingCountry} {thumbprint} from {run.Label} (PKD {run.Origin}){(waits ? "; waits" : "; in use")}"), cancellationToken);
        }

        if (issuers.Count > 0)
        {
            await SvcTrustStore.TellOthersAsync(home, settings, waits ? "waiting" : "added", run.Actor, run.Id, run.Staged, [.. issuers], now, cancellationToken);
        }

        foreach (var crl in content.Crls)
        {
            if (await ApplyCrlAsync(crl, anchors, run, cancellationToken))
            {
                run.CrlsApplied++;
            }
            else
            {
                run.CrlsIgnored++;
            }
        }

        run.Signers = content.MasterLists.Count == 0 ? null : Truncate(string.Join("; ", content.MasterLists.Select(m =>
            m.SignatureValid ? $"{m.Signer}: signature valid, {(m.ChainedTo is null ? "signer's CSCA not found" : "issued by " + m.ChainedTo)}, {m.Certificates} certificates" : $"{m.Signer}: signature invalid, list refused")), 2000);
        run.Problem = content.Problems.Count == 0 ? null : Truncate(string.Join("; ", content.Problems), 2000);
        run.Succeeded = content.MasterLists.All(m => m.SignatureValid);
        await RecordAsync(run, cancellationToken);
    }

    /// <summary>Applies a CRL to the CSCA that signed it, if newer than the one held. Unmatched or unverifiable CRLs are ignored.</summary>
    private async Task<bool> ApplyCrlAsync(byte[] der, List<TrustAnchor> anchors, PkdImportRun run, CancellationToken cancellationToken)
    {
        X500DistinguishedName issuer;
        try
        {
            issuer = PkdReader.CrlIssuer(der);
        }
        catch (Exception e) when (e is CryptographicException or System.Formats.Asn1.AsnContentException)
        {
            return false;
        }

        foreach (var anchor in anchors)
        {
            using var csca = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(anchor.Certificate));
            if (!csca.SubjectName.RawData.AsSpan().SequenceEqual(issuer.RawData))
            {
                continue;
            }

            CrlContent crl;
            try
            {
                crl = CrlReader.ReadAndVerify(der, csca);
            }
            catch (CryptographicException)
            {
                continue;
            }

            if (anchor.CrlThisUpdate is { } held && crl.ThisUpdate <= held)
            {
                return false;
            }

            anchor.Crl = Convert.ToBase64String(der);
            anchor.CrlThisUpdate = crl.ThisUpdate;
            anchor.CrlNextUpdate = crl.NextUpdate;
            anchor.RevokedSerials = string.Join(',', crl.RevokedSerials);
            anchor.CrlImportedBy = run.Actor;
            anchor.CrlImportedAt = timeProvider.GetUtcNow();
            await audit.AppendAsync(home.Session, new AuditEntry(run.Actor, "trust-store.crl-imported", AuditOutcomes.Succeeded, TargetType: nameof(TrustAnchor), TargetId: anchor.Id.ToString(), Reason: $"{crl.RevokedSerials.Count} revoked, next update {crl.NextUpdate:O}, from {run.Label} (PKD {run.Origin})"), cancellationToken);
            return true;
        }

        return false;
    }

    private async Task RecordAsync(PkdImportRun run, CancellationToken cancellationToken)
    {
        if (run.Problem is not null && run.Certificates == 0 && run.CrlsApplied == 0)
        {
            run.Succeeded = false;
        }

        await home.Session.SaveAsync(run, cancellationToken);
        await audit.AppendAsync(home.Session, new AuditEntry(run.Actor, "trust-store.pkd-run", run.Succeeded ? AuditOutcomes.Succeeded : AuditOutcomes.Failed, TargetType: nameof(PkdImportRun), TargetId: run.Id.ToString(), Reason: Truncate($"{run.Label}: {Summary(run)}", 500)), cancellationToken);
    }

    private Uri CheckUrl(string? value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
        {
            throw ServiceProblemException.Invalid("url", "give a full https address");
        }

        if (url.Scheme == Uri.UriSchemeHttp && !options.AllowHttp)
        {
            throw ServiceProblemException.Invalid("url", "only https addresses are allowed");
        }

        if (!string.IsNullOrEmpty(url.UserInfo))
        {
            throw ServiceProblemException.Invalid("url", "the address may not carry a user name or password");
        }

        if (!options.AllowedHosts.Contains(url.Host, StringComparer.OrdinalIgnoreCase))
        {
            throw ServiceProblemException.Invalid("url", $"the host {url.Host} is not in the allowed PKD hosts (TrustStore:Pkd:AllowedHosts)");
        }

        return url;
    }

    private static List<string> Countries(IReadOnlyList<string>? values)
    {
        var list = (values ?? []).Select(c => c.Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (list.Any(c => c.Length != 3 || !c.All(char.IsAsciiLetterUpper)))
        {
            throw ServiceProblemException.Invalid("countries", "use three-letter country codes");
        }

        return list;
    }

    private static string Summary(PkdImportRun run) => run.Problem is not null && run.Certificates == 0 && run.CrlsApplied == 0
        ? run.Problem
        : $"{run.Certificates} certificates read, {run.Staged} new (waiting for approval), {run.Duplicates} already held, {run.Skipped} skipped, {run.CrlsApplied} CRLs applied, {run.CrlsIgnored} CRLs ignored";

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";

    private static PkdSourceView ToView(PkdSource s) => new(
        s.Id, s.Name, s.Url, JsonSerializer.Deserialize<List<string>>(s.CountriesJson, Json) ?? [], s.Enabled, s.PullEveryHours, s.LastPulledAt, s.LastSucceeded, s.LastResult, s.CreatedBy, s.CreatedAt);

    private static PkdRunView ToView(PkdImportRun r) => new(
        r.Id, r.SourceId, r.Origin, r.Label, r.Actor, r.RanAt, r.Succeeded, r.Certificates, r.Staged, r.Duplicates, r.Skipped, r.CrlsApplied, r.CrlsIgnored, r.Signers, r.Problem);
}
