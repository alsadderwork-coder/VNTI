using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Operator;

public sealed record StatementLine(string Recipient, string LineCode, string? AccountCode, decimal Collected, decimal Refunded, decimal ChargedBack, decimal Net, decimal Tax);

public sealed record StatementBody(string Country, string Currency, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<StatementLine> Lines, decimal GovernmentNet, decimal PlatformNet, decimal TaxIncluded, int Entries, int Payments);

public sealed record OpenBalance(string Country, string Currency, decimal GovernmentNet, decimal PlatformNet, int Entries, DateTimeOffset From, DateTimeOffset To);

public sealed record StatementView(Guid Id, string Country, string Currency, DateTimeOffset From, DateTimeOffset To, decimal GovernmentNet, decimal PlatformNet, decimal TaxIncluded, int Entries,
    string Digest, string Status, string PreparedBy, DateTimeOffset PreparedAt, string? TransferReference, DateOnly? TransferredOn, decimal? TransferAmount, string? RecordedBy, DateTimeOffset? RecordedAt, StatementBody? Body = null);

public sealed record CountryOverview(string Country, string? Name, int Payments, int Paid, IReadOnlyList<CurrencyTotal> Totals, DateTimeOffset? LastPaymentAt, DateTimeOffset? LastSettledAt);

public sealed record CurrencyTotal(string Currency, decimal GovernmentCollected, decimal PlatformCollected, decimal OwedNow, decimal Settled);

/// <summary>
/// ADR-073 decision 4: what the operator owes each country. A statement takes every ledger row of a country and
/// currency that is in no statement yet, sums it by line and recipient, and fixes a SHA-256 digest of its body. A
/// finance user then records the transfer of the government net; the statement is settled. Rows never move between
/// statements, so a refund after a settled statement shows as a negative amount in the next one.
/// </summary>
public sealed class SvcOperatorSettlement(UnitOfWork unitOfWork, SvcAudit audit, OperatorSettings settings, TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<OpenBalance>> OpenAsync(CancellationToken cancellationToken)
    {
        var rows = await unitOfWork.Session.Query<OperatorLedgerEntry>().Where(e => e.StatementId == null).ToListAsync(cancellationToken);
        return rows.GroupBy(e => (e.CountryCode, e.Currency))
            .OrderBy(g => g.Key.CountryCode, StringComparer.Ordinal)
            .Select(g => new OpenBalance(g.Key.CountryCode, g.Key.Currency, Net(g, "government"), Net(g, "platform"), g.Count(), g.Min(e => e.OccurredAt), g.Max(e => e.OccurredAt)))
            .ToList();
    }

    public async Task<StatementView> PrepareAsync(string country, string currency, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var cc = country.Trim().ToUpperInvariant();
        var cur = currency.Trim().ToUpperInvariant();
        var rows = await session.Query<OperatorLedgerEntry>()
            .Where(e => e.StatementId == null && e.CountryCode == cc && e.Currency == cur)
            .WithLock(global::NHibernate.LockMode.Upgrade)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            throw ServiceProblemException.Conflict("nothing-to-settle", $"nothing collected for {cc} in {cur} since the last statement");
        }

        var body = Body(cc, cur, rows);
        var bodyJson = JsonSerializer.Serialize(body, Json);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(bodyJson)));
        var statement = OperatorStatement.Create(Guid.CreateVersion7(), cc, cur, body.From, body.To, body.GovernmentNet, body.PlatformNet, body.TaxIncluded, body.Entries, bodyJson, digest, actor, timeProvider.GetUtcNow());
        await session.SaveAsync(statement, cancellationToken);
        foreach (var row in rows)
        {
            row.StatementId = statement.Id;
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "operator.statement-prepared", AuditOutcomes.Succeeded, cc, TargetType: "statement", TargetId: statement.Id.ToString(), Reason: $"{body.GovernmentNet} {cur} owed"), cancellationToken);
        return View(statement, body);
    }

    public async Task<StatementView> RecordTransferAsync(Guid id, string reference, DateOnly transferredOn, decimal amount, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var statement = await session.GetAsync<OperatorStatement>(id, global::NHibernate.LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("statement");
        if (statement.Status != OperatorStatementStatuses.Prepared)
        {
            throw ServiceProblemException.Conflict("already-settled", "the transfer for this statement is already recorded");
        }

        if (string.IsNullOrWhiteSpace(reference) || reference.Trim().Length > 100)
        {
            throw ServiceProblemException.Invalid("reference", "give the bank transfer reference (up to 100 characters)");
        }

        if (amount != statement.GovernmentNet)
        {
            throw ServiceProblemException.Invalid("amount", $"the transfer must be the amount owed: {statement.GovernmentNet} {statement.Currency}");
        }

        if (transferredOn > DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime))
        {
            throw ServiceProblemException.Invalid("date", "the transfer date cannot be in the future");
        }

        statement.Status = OperatorStatementStatuses.Settled;
        statement.TransferReference = reference.Trim();
        statement.TransferredOn = transferredOn;
        statement.TransferAmount = amount;
        statement.RecordedBy = actor;
        statement.RecordedAt = timeProvider.GetUtcNow();
        await audit.AppendAsync(session, new AuditEntry(actor, "operator.transfer-recorded", AuditOutcomes.Succeeded, statement.CountryCode, TargetType: "statement", TargetId: statement.Id.ToString(), Reason: statement.TransferReference), cancellationToken);
        return View(statement, null);
    }

    public async Task<IReadOnlyList<StatementView>> ListAsync(string? country, CancellationToken cancellationToken)
    {
        var query = unitOfWork.Session.Query<OperatorStatement>();
        if (!string.IsNullOrWhiteSpace(country))
        {
            var cc = country.Trim().ToUpperInvariant();
            query = query.Where(s => s.CountryCode == cc);
        }

        return (await query.OrderByDescending(s => s.PreparedAt).Take(200).ToListAsync(cancellationToken)).Select(s => View(s, null)).ToList();
    }

    public async Task<StatementView> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var statement = await unitOfWork.Session.GetAsync<OperatorStatement>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("statement");
        return View(statement, JsonSerializer.Deserialize<StatementBody>(statement.BodyJson, Json));
    }

    /// <summary>Per configured country: payments, collected per currency and recipient, owed now, settled so far.</summary>
    public async Task<IReadOnlyList<CountryOverview>> OverviewAsync(CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var payments = await session.Query<OperatorPayment>().Select(p => new { p.CountryCode, p.Status, p.CreatedAt }).ToListAsync(cancellationToken);
        var ledger = await session.Query<OperatorLedgerEntry>().Select(e => new { e.CountryCode, e.Currency, e.Recipient, e.Kind, e.Amount, e.StatementId }).ToListAsync(cancellationToken);
        var statements = await session.Query<OperatorStatement>().Select(s => new { s.Id, s.CountryCode, s.Status, s.RecordedAt }).ToListAsync(cancellationToken);
        var settledIds = statements.Where(s => s.Status == OperatorStatementStatuses.Settled).Select(s => s.Id).ToHashSet();
        var countries = settings.Countries.Keys.Select(k => k.ToUpperInvariant()).Union(payments.Select(p => p.CountryCode)).Distinct().Order(StringComparer.Ordinal);
        return countries.Select(cc =>
        {
            var mine = payments.Where(p => p.CountryCode == cc).ToList();
            var rows = ledger.Where(e => e.CountryCode == cc).ToList();
            var totals = rows.GroupBy(e => e.Currency).Select(g => new CurrencyTotal(
                g.Key,
                g.Where(e => e.Recipient == "government" && e.Kind == OperatorLedgerKinds.Collected).Sum(e => e.Amount),
                g.Where(e => e.Recipient == "platform" && e.Kind == OperatorLedgerKinds.Collected).Sum(e => e.Amount),
                g.Where(e => e.Recipient == "government" && (e.StatementId is null || !settledIds.Contains(e.StatementId.Value))).Sum(e => e.Amount),
                g.Where(e => e.Recipient == "government" && e.StatementId is { } s && settledIds.Contains(s)).Sum(e => e.Amount))).ToList();
            return new CountryOverview(cc, settings.Countries.TryGetValue(cc, out var c) ? c.Name : null, mine.Count,
                mine.Count(p => OperatorPaymentStatuses.Captured.Contains(p.Status)), totals,
                mine.Count > 0 ? mine.Max(p => p.CreatedAt) : null,
                statements.Where(s => s.CountryCode == cc && s.RecordedAt is not null).Select(s => s.RecordedAt).Max());
        }).ToList();
    }

    public static StatementBody Body(string country, string currency, IReadOnlyList<OperatorLedgerEntry> rows)
    {
        var lines = rows.GroupBy(e => (e.Recipient, e.LineCode, e.AccountCode))
            .OrderBy(g => g.Key.Recipient, StringComparer.Ordinal).ThenBy(g => g.Key.LineCode, StringComparer.Ordinal)
            .Select(g => new StatementLine(g.Key.Recipient, g.Key.LineCode, g.Key.AccountCode,
                g.Where(e => e.Kind == OperatorLedgerKinds.Collected).Sum(e => e.Amount),
                g.Where(e => e.Kind == OperatorLedgerKinds.Refunded).Sum(e => e.Amount),
                g.Where(e => e.Kind == OperatorLedgerKinds.ChargedBack).Sum(e => e.Amount),
                g.Sum(e => e.Amount), g.Sum(e => e.TaxAmount)))
            .ToList();
        return new StatementBody(country, currency, rows.Min(e => e.OccurredAt), rows.Max(e => e.OccurredAt), lines,
            Net(rows, "government"), Net(rows, "platform"), rows.Sum(e => e.TaxAmount), rows.Count, rows.Select(e => e.PaymentId).Distinct().Count());
    }

    private static decimal Net(IEnumerable<OperatorLedgerEntry> rows, string recipient) => rows.Where(e => e.Recipient == recipient).Sum(e => e.Amount);

    private static StatementView View(OperatorStatement s, StatementBody? body) =>
        new(s.Id, s.CountryCode, s.Currency, s.PeriodFrom, s.PeriodTo, s.GovernmentNet, s.PlatformNet, s.TaxIncluded, s.Entries, s.Digest, s.Status, s.PreparedBy, s.PreparedAt,
            s.TransferReference, s.TransferredOn, s.TransferAmount, s.RecordedBy, s.RecordedAt, body);
}
