// VNTI administration (AMAN's Aman.Admin): operator commands only. ADR-052 moved the operations console's screens into
// the government portal, so this process no longer serves pages.
if (Vnti.Admin.Commands.AdminCommands.IsCommand(args))
{
    return await Vnti.Admin.Commands.AdminCommands.RunAsync(args);
}

Console.Error.WriteLine("""
    Usage: vnti-admin <command> ...
      migrate <home|vault|node|operator> [country]    SQL migrations of one store (ADR-010)
      dev-setup [folder] [countries] ...      development-only secrets for the local stack
      seed status [country]                   demo seed files and what each node applied (ADR-050)
      trust <command> ...                     offline trust ceremony (ADR-002)
    """);
return 2;
