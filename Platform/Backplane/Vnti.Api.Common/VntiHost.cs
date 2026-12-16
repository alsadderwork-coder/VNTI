namespace Vnti.Api.Common;

/// <summary>Which of a deployment's two processes this is (ADR-044).</summary>
public enum VntiHost
{
    /// <summary>Vnti.Api.Main: traveller, officer, platform and administration APIs, workflow, scheduled work.</summary>
    Main,

    /// <summary>Vnti.Api.Integration: federation in and out, provider callbacks, movement feeds, machine tokens.</summary>
    Integration,
}

/// <summary>The process kind, for code that must behave differently in Main and Integration.</summary>
public sealed record VntiHostRole(VntiHost Host);
