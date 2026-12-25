using System.Reflection;
using System.Text.Json;

namespace Vnti.Wallet.Core.Texts;

/// <summary>The files the traveller portal writes for the app (app-texts.mjs), read from this assembly.</summary>
internal static class Embedded
{
    public static T Read<T>(string name, JsonSerializerOptions? options = null)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"texts/{name}") ?? throw new InvalidOperationException($"{name} is not in the app.");
        return JsonSerializer.Deserialize<T>(stream, options) ?? throw new InvalidOperationException($"{name} is empty.");
    }
}
