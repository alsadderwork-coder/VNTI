using Vnti.Admin.DevSetup;

namespace Vnti.Admin.Commands;

/// <summary><c>vnti-admin dev-setup</c>: development-only keys, trust bundle and settings for the local stack, formerly Vnti.Admin.DevSetup. Never for production.</summary>
public static class DevSetupCommand
{
    /// <summary>
    /// Layout of the generated secrets. Raise it when the env files change in a way old secrets cannot serve, so dev-setup
    /// tells the developer to reset instead of starting services on missing settings.
    /// </summary>
    public const string StackVersion = "adr-044";

    public const string StackVersionFile = "stack-version";

    public static int Run(string[] args)
    {
        // Usage: dotnet run --project Platform/Backplane/Vnti.Admin.DevSetup -- [output folder] [countries] [--force] [--public-host=HOST | --public-domain=DOMAIN]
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

        // --public-domain=demo.example.com: a hosted demo behind the reverse proxy (deployment/hostinger.md); every address is
        // https://<service>-<country>.<domain>, and the proxy configuration is written beside the secrets.
        var publicDomain = args.FirstOrDefault(a => a.StartsWith("--public-domain=", StringComparison.Ordinal))?["--public-domain=".Length..].Trim().TrimEnd('.').ToLowerInvariant();
        if (publicDomain is not null && (Uri.CheckHostName(publicDomain) != UriHostNameType.Dns || !publicDomain.Contains('.', StringComparison.Ordinal)))
        {
            Console.Error.WriteLine($"'{publicDomain}' is not a domain name.");
            return 1;
        }

        if (publicDomain is not null && publicHost is not null)
        {
            Console.Error.WriteLine("Use either --public-host or --public-domain, not both.");
            return 1;
        }

        var urls = publicDomain is not null ? PublicUrls.ForDomain(publicDomain)
            : publicHost is not null ? PublicUrls.ForHost(publicHost, countries)
            : PublicUrls.Default(countries);
        if (publicDomain is not null)
        {
            Directory.CreateDirectory(output);
            HostedProxy.Write(output, publicDomain, countries);
        }

        var versionFile = Path.Combine(output, StackVersionFile);
        if (File.Exists(Path.Combine(output, "trust-bundle.json")) && !force)
        {
            // Secrets from an older layout miss env files and settings the current services need (ADR-044 added the
            // integration and Business hosts), and their database password belongs to the old volume: say how to reset.
            var existing = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : "none";
            if (existing != StackVersion)
            {
                Console.Error.WriteLine($"The secrets in {output} were generated for an older version of the local stack ({existing}; this version needs {StackVersion}).");
                Console.Error.WriteLine("Reset the local stack (all its data is synthetic): docker compose -f Platform/Cloud/docker-compose.yml down -v, delete Platform/Cloud/secrets, then start it again.");
                return 3;
            }

            // ADR-047 came after this layout: add the demo credentials the countries gave each other, without a reset.
            if (CountryGrantFiles.AddMissing(output))
            {
                Console.WriteLine("Added the demo credentials between the countries (ADR-047). Recreate the node containers so they read them.");
            }

            // ADR-057 came after this layout: let the home services pull from the simulator's synthetic PKD.
            foreach (var homeEnv in Directory.GetFiles(output, "home-*.env").Where(f => !f.EndsWith("-integration.env", StringComparison.Ordinal)))
            {
                if (!File.ReadAllText(homeEnv).Contains("TrustStore__Pkd__AllowedHosts", StringComparison.Ordinal))
                {
                    File.AppendAllText(homeEnv, "TrustStore__Pkd__AllowedHosts__0=simulators\nTrustStore__Pkd__AllowHttp=true\n");
                    Console.WriteLine($"Added the PKD settings to {Path.GetFileName(homeEnv)} (ADR-057). Recreate the home containers so they read them.");
                }
            }

            // ADR-058 came after this layout: documents go to the local RustFS, one bucket per deployment.
            if (!File.Exists(Path.Combine(output, EnvFiles.RustFsSecretFile)))
            {
                var rustFsSecret = DevSecrets.Password();
                EnvFiles.WriteRustFs(output, rustFsSecret);
                foreach (var env in Directory.GetFiles(output, "home-*.env").Concat(Directory.GetFiles(output, "node-*.env")).Where(f => !f.EndsWith("-integration.env", StringComparison.Ordinal)))
                {
                    if (!File.ReadAllText(env).Contains("ObjectStorage__", StringComparison.Ordinal))
                    {
                        File.AppendAllText(env, EnvFiles.ObjectStorageLines(rustFsSecret));
                    }
                }

                Console.WriteLine("Added RustFS object storage (ADR-058) to the home and node settings. Run docker compose up -d so rustfs starts and the services read them.");
            }

            // ADR-073 came after this layout: the operator service, its portal and the shared content key.
            if (OperatorFiles.AddMissing(output))
            {
                Console.WriteLine("Added the operator service (ADR-073). Run docker compose up -d so the migrator creates its database and the home services read the content key.");
            }

            // ADR-082 came after this layout: the simulated Google Wallet, at the simulators' own public address.
            const string simulatorAddress = "Simulator__PublicBaseUrl=";
            var simulator = File.ReadLines(Path.Combine(output, "simulators.env")).FirstOrDefault(l => l.StartsWith(simulatorAddress, StringComparison.Ordinal))?[simulatorAddress.Length..];
            foreach (var homeEnv in Directory.GetFiles(output, "home-*.env").Where(f => simulator is not null && !f.EndsWith("-integration.env", StringComparison.Ordinal)))
            {
                if (!File.ReadAllText(homeEnv).Contains("PhoneWallet__", StringComparison.Ordinal))
                {
                    File.AppendAllText(homeEnv, $"PhoneWallet__SimulatorUrl={simulator}\n");
                    Console.WriteLine($"Added the simulated Google Wallet to {Path.GetFileName(homeEnv)} (ADR-082). Recreate the home containers so they read it.");
                }
            }

            // ADR-075, 25 December 2026: only a local stack compares the selfie with the photo of a chip it cannot verify.
            foreach (var homeEnv in Directory.GetFiles(output, "home-*.env").Where(f => !f.EndsWith("-integration.env", StringComparison.Ordinal)))
            {
                var settings = File.ReadAllLines(homeEnv);
                if (settings.Contains("ASPNETCORE_ENVIRONMENT=Development") && !settings.Any(l => l.StartsWith(EnvFiles.CompareUnverifiedChips, StringComparison.Ordinal)))
                {
                    File.AppendAllText(homeEnv, $"{EnvFiles.CompareUnverifiedChips}true\n");
                    Console.WriteLine($"Added the comparison with unverified chips to {Path.GetFileName(homeEnv)} (ADR-075). Recreate the home containers so they read it.");
                }
            }

            // ADR-093 came after this layout: the simulated national register also answers about unpaid fines, asked with the passport.
            foreach (var nodeEnv in Directory.GetFiles(output, "node-*.env").Where(f => !f.EndsWith("-integration.env", StringComparison.Ordinal)))
            {
                var text = File.ReadAllText(nodeEnv);
                if (text.Contains("Workflow__Connections__national-register__BaseUrl=http://simulators:", StringComparison.Ordinal) && !text.Contains(EnvFiles.NationalRegisterPersonalData, StringComparison.Ordinal))
                {
                    File.AppendAllText(nodeEnv, $"{EnvFiles.NationalRegisterPersonalData}true\n");
                    Console.WriteLine($"Allowed the simulated national register in {Path.GetFileName(nodeEnv)} to be asked about fines (ADR-093). Recreate the node containers so they read it.");
                }
            }

            Console.WriteLine($"Secrets already exist in {output}. Use --force to regenerate (then reset the local databases).");
            DemoData.Write(output);
            return 0;
        }

        var set = DevSecrets.Generate(output, countries, nodeBaseUrl: urls.Node, homeBaseUrl: urls.Home);
        EnvFiles.Write(set, DevSecrets.Password(), urls);
        OperatorFiles.AddMissing(output);
        File.WriteAllText(versionFile, StackVersion);
        DemoData.Write(output);
        Console.WriteLine($"Development secrets written to {output}");
        Console.WriteLine($"Sign-ins: {Path.Combine(output, "credentials.txt")}");
        return 0;
    }
}
