using Vnti.DevSetup;

// Usage: dotnet run --project Platform/Backplane/Vnti.DevSetup -- [output folder] [countries] [--force]
// Default: Platform/Cloud/secrets for SA,AE. Existing secrets are kept unless --force is given,
// because new field keys make data already stored in the local databases unreadable.
var positional = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
var output = Path.GetFullPath(positional.ElementAtOrDefault(0) ?? Path.Combine("Platform", "Cloud", "secrets"));
var countries = (positional.ElementAtOrDefault(1) ?? "SA,AE").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var force = args.Contains("--force");

if (File.Exists(Path.Combine(output, "trust-bundle.json")) && !force)
{
    Console.WriteLine($"Secrets already exist in {output}. Use --force to regenerate (then reset the local databases).");
    return 0;
}

var set = DevSecrets.Generate(output, countries);
EnvFiles.Write(set, DevSecrets.Password());
Console.WriteLine($"Development secrets written to {output}");
Console.WriteLine($"Sign-ins: {Path.Combine(output, "credentials.txt")}");
return 0;
