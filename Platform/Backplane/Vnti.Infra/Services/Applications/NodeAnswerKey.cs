using System.Security.Cryptography;
using Vnti.Contracts.Credentials;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Applications;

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

    /// <summary>
    /// ADR-095: the package with the home country's risk level opened, or without one when it cannot be read. It is only taken
    /// from the traveller's home country about its own citizen, and never changes this country's own assessment.
    /// </summary>
    public SubmissionPackageV1 OpenHomeAssessment(SubmissionPackageV1 package)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (package.SealedHomeAssessment is not { } closed)
        {
            return package;
        }

        HomeAssessmentV1? opened = null;
        if (key is not null && keyId is not null)
        {
            try
            {
                opened = SealedAnswers.Open(closed, package.ProductCode, key, keyId).GetValueOrDefault("homeAssessment") is { } json
                    ? System.Text.Json.JsonSerializer.Deserialize<HomeAssessmentV1>(json, Messaging.Outbox.JsonOptions) : null;
            }
            catch (Exception e) when (e is CredentialException or System.Text.Json.JsonException or CryptographicException)
            {
                opened = null;
            }
        }

        return package with { HomeAssessment = opened, SealedHomeAssessment = null };
    }
}
