using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Vnti.Core.Services.Movement;

/// <summary>
/// Finds the time zone a border feed names, an IANA name such as America/Port_of_Spain. Windows keeps its zones under
/// other names, and .NET translates IANA names only through its ICU support, which InvariantGlobalization turns off for
/// the whole platform. A service on Windows therefore asks the ICU library that is part of Windows (10 1903, Server 2022
/// or later) for the Windows name. Linux hosts read IANA names directly and never reach that call.
/// </summary>
internal static class SourceTimeZones
{
    private const int MaxNameLength = 128;

    /// <returns>The zone, or null when this host does not know the name.</returns>
    public static TimeZoneInfo? Find(string name)
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone))
        {
            return zone;
        }

        return OperatingSystem.IsWindows() && WindowsName(name) is { } windowsName && TimeZoneInfo.TryFindSystemTimeZoneById(windowsName, out zone) ? zone : null;
    }

    [SupportedOSPlatform("windows")]
    private static string? WindowsName(string name)
    {
        var buffer = new char[MaxNameLength];
        var status = 0;
        try
        {
            // A positive status is an ICU error; length 0 means ICU has no Windows zone for the name.
            var length = ucal_getWindowsTimeZoneID(name, name.Length, buffer, buffer.Length, ref status);
            return status <= 0 && length > 0 && length <= buffer.Length ? new string(buffer, 0, length) : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [DllImport("icu.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ucal_getWindowsTimeZoneID(string id, int length, [Out] char[] windowsId, int windowsIdCapacity, ref int status);
}
