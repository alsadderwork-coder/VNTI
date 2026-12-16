using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Entities;

namespace Vnti.Core.Services.Audit;

/// <summary>
/// Computes the chain hash of an audit event: SHA-256 over a length-prefixed canonical encoding of
/// every recorded field plus the previous hash. Length prefixes make field boundaries unambiguous.
/// Times are truncated to whole microseconds because PostgreSQL stores timestamptz at that precision.
/// </summary>
public static class AuditHasher
{
    public const string GenesisHash = "0000000000000000000000000000000000000000000000000000000000000000";

    public static DateTimeOffset Normalise(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % 10), TimeSpan.Zero);
    }

    public static string Compute(
        Guid id,
        long sequence,
        DateTimeOffset occurredAt,
        AuditEntry entry,
        string previousHash)
    {
        var builder = new StringBuilder(256);
        Append(builder, "v1");
        Append(builder, id.ToString("D"));
        Append(builder, sequence.ToString(CultureInfo.InvariantCulture));
        Append(builder, Normalise(occurredAt).ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture));
        Append(builder, entry.CountryCode);
        Append(builder, entry.ActorId);
        Append(builder, entry.ActorRole);
        Append(builder, entry.Action);
        Append(builder, entry.TargetType);
        Append(builder, entry.TargetId);
        Append(builder, entry.Outcome);
        Append(builder, entry.Reason);
        Append(builder, entry.Purpose);
        Append(builder, entry.CorrelationId);
        Append(builder, previousHash);

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexStringLower(digest);
    }

    public static string Compute(AuditEvent stored) => Compute(
        stored.Id,
        stored.Sequence,
        stored.OccurredAt,
        new AuditEntry(
            stored.ActorId,
            stored.Action,
            stored.Outcome,
            stored.CountryCode,
            stored.ActorRole,
            stored.TargetType,
            stored.TargetId,
            stored.Reason,
            stored.Purpose,
            stored.CorrelationId),
        stored.PreviousHash);

    private static void Append(StringBuilder builder, string? value)
    {
        // null and empty are distinct: null is encoded as length -1.
        builder.Append(value is null ? -1 : value.Length).Append(':').Append(value).Append('|');
    }
}
