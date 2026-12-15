namespace Vnti.Core.Services.Messaging;

/// <summary>
/// The thin member directory (ADR-031): which deployments currently take part, as listed in the signed trust
/// bundle. It holds no traveller data. Used to address broadcasts such as catalogue publications.
/// </summary>
public interface IMemberDirectory
{
    /// <summary>Every country's traveller home service with a current entry (home:CC).</summary>
    IReadOnlyList<string> HomeServices();

    /// <summary>Every National Node with a current entry (node:CC).</summary>
    IReadOnlyList<string> Nodes();

    /// <summary>
    /// The key a country's node publishes for sealed destination answers (ADR-037), from its root-signed entry, or null
    /// when it publishes none.
    /// </summary>
    AnswerKey? AnswerKeyFor(string country);
}

/// <param name="Jwk">The public P-256 JWK as JSON (use "enc", alg ECDH-ES).</param>
/// <param name="SignedEntry">The node's trust entry as its country root signed it, so a client can check the key itself.</param>
public sealed record AnswerKey(string Country, string KeyId, string Jwk, string SignedEntry);
