using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Federation;

namespace Vnti.Admin.Commands;

/// <summary><c>vnti-admin trust ...</c>: the offline trust ceremony (ADR-002), formerly Vnti.TrustTool.</summary>
public static class TrustCommand
{
    public static int Run(string[] args)
    {
        // Offline trust ceremony tool (ADR-002). Run on the root key holder's offline machine under dual control.
        // Commands print to standard output; nothing is sent anywhere.
        //   public-jwk  --key deployment.pem
        //   sign-entry  --authority JM --deployment node:JM --country JM --root-key jm-root.pem --key fed-1.pem [--key fed-2.pem] [--days 365]
        //   revoke      --authority JM --deployment node:JM --country JM --root-key jm-root.pem --kid <kid> [--kid <kid>]
        //   bundle-add  --bundle trust-bundle.json (--entry <jws> | --revocation <jws>)
        // ADR-032: the operator's platform fee schedule for one country (JSON: country, currency, amount, expeditedAmount,
        // label, accountCode, taxRatePercent, version), signed with the operator root; give the output file to that country's node.
        //   sign-platform-fee --root-key operator-root.pem --schedule platform-fee-jm.json
        // X.509 (ADR-027): a country credential CA or the operator wallet provider CA, and ES256 signing certificates under it.
        //   create-ca   --name "VNTI JM credential CA" --key-out jm-credential-ca.pem --cert-out jm-credential-ca.crt [--years 10]
        //   issue-cert  --ca-key jm-credential-ca.pem --ca-cert jm-credential-ca.crt --name "VNTI JM credential issuer" --uri https://node.jm.example
        //               --key-out node-credential-ec.pem --chain-out node-credential-chain.pem [--days 365]
        //   bundle-add-ca --bundle trust-bundle.json --authority JM --purpose credential|wallet-provider --cert jm-credential-ca.crt
        if (args.Length == 0)
        {
            Console.Error.WriteLine("usage: Vnti.Admin trust public-jwk | sign-entry | revoke | bundle-add (see the TrustCommand header)");
            return 2;
        }

        var options = Options.Parse(args.Skip(1));
        try
        {
            switch (args[0])
            {
                case "public-jwk":
                    var jwk = Keys.Public(options.One("key"));
                    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { kty = jwk.Kty, n = jwk.N, e = jwk.E, kid = jwk.Kid, alg = jwk.Alg, use = "sig" }));
                    return 0;
                case "sign-entry":
                {
                    var root = Keys.Signing(options.One("root-key"));
                    var now = DateTimeOffset.UtcNow;
                    var days = int.Parse(options.Optional("days") ?? "365", System.Globalization.CultureInfo.InvariantCulture);
                    var keys = options.All("key").Select(Keys.Public).ToList();
                    Console.WriteLine(TrustEntryIssuer.Sign(options.One("authority"), options.One("deployment"), options.Optional("country"), keys, now.AddMinutes(-1), now.AddDays(days), root));
                    return 0;
                }

                case "sign-platform-fee":
                {
                    using var schedule = System.Text.Json.JsonDocument.Parse(File.ReadAllText(options.One("schedule")));
                    Console.WriteLine(SignedDocument.Sign(FederationProtocol.PlatformFeeType, FederationProtocol.OperatorAuthority, schedule.RootElement.Clone(), DateTimeOffset.UtcNow, null, Keys.Signing(options.One("root-key"))));
                    return 0;
                }

                case "revoke":
                    Console.WriteLine(TrustEntryIssuer.Revoke(options.One("authority"), options.One("deployment"), options.Optional("country"), options.All("kid"), DateTimeOffset.UtcNow, Keys.Signing(options.One("root-key"))));
                    return 0;
                case "bundle-add":
                {
                    var path = options.One("bundle");
                    var bundle = TrustBundle.Parse(File.ReadAllText(path));
                    var entry = options.Optional("entry");
                    var revocation = options.Optional("revocation");
                    if (entry is null == (revocation is null))
                    {
                        throw new ArgumentException("give exactly one of --entry or --revocation");
                    }

                    bundle = entry is not null
                        ? bundle with { Entries = [.. bundle.Entries, entry] }
                        : bundle with { Revocations = [.. bundle.Revocations ?? [], revocation!] };
                    File.WriteAllText(path, bundle.ToJson());
                    Console.WriteLine($"{path}: {bundle.Entries.Count} entries, {bundle.Revocations?.Count ?? 0} revocations");
                    return 0;
                }

                case "create-ca":
                {
                    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                    var now = DateTimeOffset.UtcNow;
                    var years = int.Parse(options.Optional("years") ?? "10", System.Globalization.CultureInfo.InvariantCulture);
                    var ca = Vnti.Contracts.Credentials.CertificateFactory.CreateRoot(key, options.One("name"), now.AddMinutes(-5), now.AddYears(years));
                    File.WriteAllText(options.One("key-out"), key.ExportPkcs8PrivateKeyPem());
                    File.WriteAllText(options.One("cert-out"), ca.ExportCertificatePem());
                    Console.WriteLine($"CA {ca.Subject}, valid until {ca.NotAfter:yyyy-MM-dd}");
                    return 0;
                }

                case "issue-cert":
                {
                    using var caKey = ECDsa.Create();
                    caKey.ImportFromPem(File.ReadAllText(options.One("ca-key")));
                    var ca = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(File.ReadAllText(options.One("ca-cert")));
                    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                    var now = DateTimeOffset.UtcNow;
                    var days = int.Parse(options.Optional("days") ?? "365", System.Globalization.CultureInfo.InvariantCulture);
                    var leaf = Vnti.Contracts.Credentials.CertificateFactory.CreateLeaf(ca, caKey, key, options.One("name"), options.Optional("uri"), now.AddMinutes(-5), now.AddDays(days));
                    File.WriteAllText(options.One("key-out"), key.ExportPkcs8PrivateKeyPem());
                    File.WriteAllText(options.One("chain-out"), leaf.ExportCertificatePem());
                    Console.WriteLine($"Certificate {leaf.Subject} ({Vnti.Contracts.Credentials.X509Trust.Hash(leaf)}), valid until {leaf.NotAfter:yyyy-MM-dd}");
                    return 0;
                }

                case "bundle-add-ca":
                {
                    var path = options.One("bundle");
                    var bundle = TrustBundle.Parse(File.ReadAllText(path));
                    var purpose = options.One("purpose");
                    if (purpose is not (CertificatePurposes.Credential or CertificatePurposes.WalletProvider))
                    {
                        throw new ArgumentException("--purpose is credential or wallet-provider");
                    }

                    var certificate = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(File.ReadAllText(options.One("cert")));
                    var authority = options.One("authority");
                    var roots = (bundle.CertificateRoots ?? []).ToList();
                    var existing = roots.FindIndex(r => r.Authority == authority && r.Purpose == purpose);
                    var encoded = Convert.ToBase64String(certificate.RawData);
                    if (existing >= 0)
                    {
                        roots[existing] = roots[existing] with { Certificates = [.. roots[existing].Certificates.Where(c => c != encoded), encoded] };
                    }
                    else
                    {
                        roots.Add(new TrustBundle.CertificateRoot(authority, purpose, [encoded]));
                    }

                    File.WriteAllText(path, (bundle with { CertificateRoots = roots }).ToJson());
                    Console.WriteLine($"{path}: {roots.Count} certificate root groups");
                    return 0;
                }

                default:
                    Console.Error.WriteLine($"unknown command '{args[0]}'");
                    return 2;
            }
        }
        catch (Exception e) when (e is ArgumentException or IOException or CryptographicException or FormatException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}

internal sealed class Options(ILookup<string, string> values)
{
    public static Options Parse(IEnumerable<string> args)
    {
        var list = args.ToList();
        var pairs = new List<(string, string)>();
        for (var i = 0; i < list.Count; i++)
        {
            if (!list[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= list.Count)
            {
                throw new ArgumentException($"expected --name value at '{list[i]}'");
            }

            pairs.Add((list[i][2..], list[++i]));
        }

        return new Options(pairs.ToLookup(p => p.Item1, p => p.Item2));
    }

    public string One(string name) => values[name].SingleOrDefault() ?? throw new ArgumentException($"--{name} is required");

    public string? Optional(string name) => values[name].SingleOrDefault();

    public IReadOnlyList<string> All(string name) => values[name].ToList() is { Count: > 0 } list ? list : throw new ArgumentException($"--{name} is required");
}

internal static class Keys
{
    public static JsonWebKey Public(string pemPath)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(pemPath));
        var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(rsa.ExportParameters(false)));
        jwk.Kid = Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint());
        jwk.Alg = SecurityAlgorithms.RsaSha256;
        return jwk;
    }

    public static SigningCredentials Signing(string pemPath)
    {
        var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(pemPath));
        var kid = Public(pemPath).Kid;
        return new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = kid }, SecurityAlgorithms.RsaSha256);
    }
}
