using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using Vnti.Federation;

// Offline trust ceremony tool (ADR-002). Run on the root key holder's offline machine under dual control.
// Commands print to standard output; nothing is sent anywhere.
//   public-jwk  --key deployment.pem
//   sign-entry  --authority SA --deployment node:SA --country SA --root-key sa-root.pem --key fed-1.pem [--key fed-2.pem] [--days 365]
//   revoke      --authority SA --deployment node:SA --country SA --root-key sa-root.pem --kid <kid> [--kid <kid>]
//   bundle-add  --bundle trust-bundle.json (--entry <jws> | --revocation <jws>)
if (args.Length == 0)
{
    Console.Error.WriteLine("usage: vnti-trust public-jwk | sign-entry | revoke | bundle-add (see Program.cs header)");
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
