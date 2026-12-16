using System.Security.Cryptography;
using Vnti.Core.Services.Messaging;
using Vnti.Contracts.Credentials;

namespace Vnti.Infra.Services.Node;

/// <summary>
/// The node's private key for sealed destination answers (ADR-037), whose public half the country root publishes in the
/// node's trust entry. Null key: the node publishes none and refuses sealed answers.
/// </summary>
public sealed class NodeAnswerKey(ECDiffieHellman? key, string? keyId)
{
    public bool Available => key is not null && keyId is not null;

    public string? KeyId => keyId;

    /// <summary>The package with its sealed answers opened into <c>Answers</c>, or the package unchanged when it carries none.</summary>
    public SubmissionPackageV1 Open(SubmissionPackageV1 package)
    {
        if (package.SealedAnswers is null)
        {
            return package;
        }

        if (key is null || keyId is null)
        {
            throw new CredentialException("invalid_request", "this node publishes no key for sealed answers");
        }

        var answers = SealedAnswers.Open(package.SealedAnswers, package.ProductCode, key, keyId);
        return package with { Answers = answers, SealedAnswers = null };
    }
}
