using System.Security.Cryptography;
using System.Text;

namespace Vnti.Admin.DevSetup;

/// <summary>
/// ADR-073: the operator service of the local stack: its token and content signing keys, its env file (database, the
/// operator merchant at the simulator, one shared secret per country = that node's payment webhook secret, demo staff),
/// the simulator's secret for the operator merchant, and the home services' pinned content key. Added to an existing
/// secrets folder without a reset, since everything it needs is already there.
/// </summary>
public static class OperatorFiles
{
    public const string EnvFile = "operator.env";
    public const string TokenKey = "operator-token.pem";
    public const string ContentKey = "operator-content.pem";
    public const string ContentPublicKey = "operator-content-public.pem";

    /// <summary>Writes what is missing; true when it wrote anything.</summary>
    public static bool AddMissing(string directory)
    {
        var envPath = Path.Combine(directory, EnvFile);
        var passwordPath = Path.Combine(directory, "postgres-password");
        if (File.Exists(envPath) || !File.Exists(passwordPath))
        {
            return false;
        }

        using (var rsa = RSA.Create(3072))
        {
            File.WriteAllText(Path.Combine(directory, TokenKey), rsa.ExportPkcs8PrivateKeyPem());
        }

        using (var content = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            File.WriteAllText(Path.Combine(directory, ContentKey), content.ExportPkcs8PrivateKeyPem());
            File.WriteAllText(Path.Combine(directory, ContentPublicKey), content.ExportSubjectPublicKeyInfoPem());
        }

        var providerSecret = DevSecrets.Secret(32);
        var staffPassword = DevSecrets.Password();
        var postgresPassword = File.ReadAllText(passwordPath).Trim();
        var simulatorsPath = Path.Combine(directory, "simulators.env");
        var environment = File.Exists(simulatorsPath)
            ? DemoData.ReadEnv(simulatorsPath).GetValueOrDefault("ASPNETCORE_ENVIRONMENT") ?? "Development"
            : "Development";
        var env = new StringBuilder()
            .AppendLine($"ASPNETCORE_ENVIRONMENT={environment}")
            .AppendLine($"ConnectionStrings__Operator=Host=postgres;Port=5432;Database=vnti_operator;Username=vnti;Password={postgresPassword}")
            .AppendLine("Operator__Name=VNTI")
            .AppendLine("Operator__Issuer=https://operator.vnti.local")
            .AppendLine("Operator__Audience=vnti-operator")
            // The simulator posts the operator merchant's payment events here, inside the compose network.
            .AppendLine("Operator__PublicBaseUrl=http://operator-api:8080")
            .AppendLine("Operator__ProviderBaseUrl=http://simulators:8080")
            .AppendLine("Operator__Merchant=operator")
            .AppendLine($"Operator__ProviderWebhookSecret={providerSecret}")
            .AppendLine($"Operator__ContentKeyPath={EnvFiles.ContainerSecretsDirectory}/{ContentKey}")
            .AppendLine($"Tokens__SigningKeyPemPath={EnvFiles.ContainerSecretsDirectory}/{TokenKey}");
        foreach (var nodeEnv in Directory.GetFiles(directory, "node-*.env").Where(f => !f.EndsWith("-integration.env", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            var values = DemoData.ReadEnv(nodeEnv);
            if (values.TryGetValue("Deployment__CountryCode", out var country) && values.TryGetValue("Payments__WebhookSecret", out var secret))
            {
                env.AppendLine($"Operator__Countries__{country}__Secret={secret}")
                    .AppendLine($"Operator__Countries__{country}__Name={DemoCountries.Find(country)?.Name ?? country}");
            }
        }

        string[][] staff =
        [
            ["admin@operator.vnti.test", "operator-admin", "Operator administrator"],
            ["finance@operator.vnti.test", "operator-finance", "Operator finance"],
            ["content@operator.vnti.test", "operator-content", "Operator content editor"],
        ];
        for (var i = 0; i < staff.Length; i++)
        {
            env.AppendLine($"Operator__Accounts__{i}__Email={staff[i][0]}")
                .AppendLine($"Operator__Accounts__{i}__Password={staffPassword}")
                .AppendLine($"Operator__Accounts__{i}__Role={staff[i][1]}")
                .AppendLine($"Operator__Accounts__{i}__DisplayName={staff[i][2]}");
        }

        File.WriteAllText(envPath, env.ToString());
        if (File.Exists(simulatorsPath))
        {
            File.AppendAllText(simulatorsPath, $"Simulator__WebhookSecrets__operator={providerSecret}\n");
        }

        // Each home service pulls the shared content from the operator and pins its public key.
        foreach (var homeEnv in Directory.GetFiles(directory, "home-*.env").Where(f => !f.EndsWith("-integration.env", StringComparison.Ordinal)))
        {
            File.AppendAllText(homeEnv, $"Operator__BaseUrl=http://operator-api:8080\nOperator__ContentKeyPath={EnvFiles.ContainerSecretsDirectory}/{ContentPublicKey}\n");
        }

        var credentials = Path.Combine(directory, "credentials.txt");
        if (File.Exists(credentials))
        {
            File.AppendAllText(credentials, $"\nOperator portal (http://localhost:3020): admin@operator.vnti.test, finance@operator.vnti.test, content@operator.vnti.test / {staffPassword}\n");
        }

        return true;
    }
}
