namespace Vnti.Admin.Commands;

/// <summary>The operator commands of Vnti.Admin; without one of them the process serves the operations console.</summary>
public static class AdminCommands
{
    public static bool IsCommand(string[] args) => args.Length > 0 && args[0] is "migrate" or "dev-setup" or "trust" or "seed";

    public static async Task<int> RunAsync(string[] args)
    {
        var rest = args[1..];
        return args[0] switch
        {
            "migrate" => await MigrateCommand.RunAsync(rest),
            "dev-setup" => DevSetupCommand.Run(rest),
            "seed" => await SeedCommand.RunAsync(rest),
            _ => TrustCommand.Run(rest),
        };
    }
}
