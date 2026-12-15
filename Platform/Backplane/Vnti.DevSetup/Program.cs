using Vnti.DevSetup;

// Usage: dotnet run --project Platform/Backplane/Vnti.DevSetup -- [output folder] [countries] [--force] [--public-host=HOST]
// Default: Platform/Cloud/secrets for the default demo countries (JM,TT,BB). Existing secrets are kept unless --force is given,
// because new field keys make data already stored in the local databases unreadable.
var positional = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
var output = Path.GetFullPath(positional.ElementAtOrDefault(0) ?? Path.Combine("Platform", "Cloud", "secrets"));
var countries = (positional.ElementAtOrDefault(1) ?? string.Join(',', DemoCountries.DefaultCodes)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var force = args.Contains("--force");

// --public-host=192.168.1.20: addresses a phone on the same network can open (issuer URLs, sign-in, checkout).
var publicHost = args.FirstOrDefault(a => a.StartsWith("--public-host=", StringComparison.Ordinal))?["--public-host=".Length..];
if (publicHost is not null && Uri.CheckHostName(publicHost) == UriHostNameType.Unknown)
{
    Console.Error.WriteLine($"'{publicHost}' is not a host name or IP address.");
    return 1;
}

var urls = publicHost is null ? PublicUrls.Default(countries) : PublicUrls.ForHost(publicHost, countries);

if (File.Exists(Path.Combine(output, "trust-bundle.json")) && !force)
{
    Console.WriteLine($"Secrets already exist in {output}. Use --force to regenerate (then reset the local databases).");
    DemoData.Write(output);
    return 0;
}

var set = DevSecrets.Generate(output, countries, nodeBaseUrl: urls.Node, homeBaseUrl: urls.Home);
EnvFiles.Write(set, DevSecrets.Password(), urls);
DemoData.Write(output);
Console.WriteLine($"Development secrets written to {output}");
Console.WriteLine($"Sign-ins: {Path.Combine(output, "credentials.txt")}");
return 0;
