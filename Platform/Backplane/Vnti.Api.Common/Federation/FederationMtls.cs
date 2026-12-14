using System.Security.Cryptography.X509Certificates;

namespace Vnti.Api.Common.Federation;

/// <summary>Checks a federation peer's client certificate against the federation CA bundle and the sender id.</summary>
public sealed class FederationMtls
{
    private readonly X509Certificate2Collection _trust = [];

    public FederationMtls(FederationMtlsOptions options, TimeProvider timeProvider)
    {
        Required = options.Required;
        TimeProvider = timeProvider;
        if (Required)
        {
            if (string.IsNullOrWhiteSpace(options.CaBundlePath))
            {
                throw new InvalidOperationException("Federation:Mtls:CaBundlePath is required when Federation:Mtls:Required is true.");
            }

            _trust.ImportFromPemFile(options.CaBundlePath);
            if (_trust.Count == 0)
            {
                throw new InvalidOperationException("The federation CA bundle holds no certificate.");
            }
        }
    }

    public bool Required { get; }

    private TimeProvider TimeProvider { get; }

    /// <summary>Returns null when the certificate is acceptable for the sender, otherwise the reason.</summary>
    public string? Check(X509Certificate2? certificate, string sender)
    {
        if (!Required)
        {
            return null;
        }

        if (certificate is null)
        {
            return "no client certificate";
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.AddRange(_trust);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = TimeProvider.GetUtcNow().UtcDateTime;
        chain.ChainPolicy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.2"));
        if (!chain.Build(certificate))
        {
            return "client certificate does not chain to the federation CA";
        }

        var commonName = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        return commonName == sender ? null : $"client certificate is for '{commonName}', the envelope is from '{sender}'";
    }

    /// <summary>The client certificate this deployment presents to peers, or null when none is configured.</summary>
    public static X509Certificate2? LoadClientCertificate(FederationMtlsOptions options) =>
        string.IsNullOrWhiteSpace(options.ClientCertificatePath)
            ? null
            : X509Certificate2.CreateFromPemFile(options.ClientCertificatePath, string.IsNullOrWhiteSpace(options.ClientKeyPath) ? null : options.ClientKeyPath);
}
