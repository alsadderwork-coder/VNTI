using System.Globalization;
using System.Text.Json;

namespace Vnti.Simulation.Api;

/// <summary>One person of the seed file. Dates are yyyy-MM-dd; the photo is a JPEG or PNG.</summary>
public sealed record CivilRegisterSeedPerson(
    string? GivenNames, string? Surname, string? DateOfBirth, string? Sex, string? NationalNumber, string? PassportNumber, string? PassportExpiry, string? PhotoBase64 = null);

public sealed record CivilRegisterSeedFile(IReadOnlyList<CivilRegisterSeedPerson>? People);

/// <summary>
/// People the operator of a local stack wants on the register after every reset (Ahmad 24 December 2026), read at start
/// from a file on that computer. The file may hold a real person's data, so it is git-ignored, it is mounted read-only
/// and what goes wrong is reported by its position in the file, never with its content. A passport number that is on the
/// register already is left alone, so a correction made on the page is not undone by the next start.
/// </summary>
public sealed partial class CivilRegisterSeed(CivilRegisterOptions options, ICivilRegisterStore store, TimeProvider time, ILogger<CivilRegisterSeed> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>What the last start did, for the register page; null when there is no file.</summary>
    public string? Status { get; private set; }

    public async Task RunAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.SeedFile) || !File.Exists(options.SeedFile))
        {
            return;
        }

        IReadOnlyList<CivilRegisterSeedPerson> people;
        try
        {
            await using var file = File.OpenRead(options.SeedFile);
            people = (await JsonSerializer.DeserializeAsync<CivilRegisterSeedFile>(file, Json, ct))?.People ?? [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // A JsonException names the line, not the value.
            Status = e is JsonException j ? $"The seed file is not valid JSON (line {j.LineNumber + 1})." : "The seed file could not be read.";
            LogUnreadable(logger, Status);
            return;
        }

        var added = 0;
        var held = 0;
        var problems = new List<string>();
        for (var i = 0; i < people.Count; i++)
        {
            if (Read(people[i], out var person, out var photo, out var type) is { } problem)
            {
                problems.Add($"person {i + 1}: {problem}");
            }
            else if (await store.AddAsync(person!, photo, type, ct))
            {
                added++;
            }
            else
            {
                held++;
            }
        }

        Status = $"Seed file: {added} added, {held} already on the register" + (problems.Count == 0 ? "." : $". Not added: {string.Join("; ", problems)}");
        LogSeeded(logger, added, held, problems.Count);
    }

    /// <summary>The people added by hand, as a seed file with their photos.</summary>
    public async Task<byte[]> ExportAsync(CancellationToken ct)
    {
        var people = new List<CivilRegisterSeedPerson>();
        foreach (var p in (await store.PeopleAsync(ct)).Where(p => !p.Synthetic))
        {
            var photo = p.HasPhoto ? await store.PhotoAsync(p.Id, ct) : null;
            people.Add(new CivilRegisterSeedPerson(
                p.GivenNames, p.Surname, Date(p.DateOfBirth), p.Sex, p.NationalNumber, p.PassportNumber, Date(p.PassportExpiry),
                photo is { } held ? Convert.ToBase64String(held.Photo) : null));
        }

        return JsonSerializer.SerializeToUtf8Bytes(new CivilRegisterSeedFile(people), Json);

        static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private string? Read(CivilRegisterSeedPerson seed, out CivilPerson? person, out byte[]? photo, out string? type)
    {
        (person, photo, type) = (null, null, null);
        if (!string.IsNullOrWhiteSpace(seed.PhotoBase64))
        {
            try
            {
                photo = Convert.FromBase64String(seed.PhotoBase64);
            }
            catch (FormatException)
            {
                return "photoBase64 is not base64.";
            }
        }

        return CivilRegisterEndpoints.ReadPerson(
            seed.GivenNames, seed.Surname, seed.NationalNumber, seed.PassportNumber, seed.Sex, seed.DateOfBirth, seed.PassportExpiry, photo, time.GetUtcNow(), out person, out type);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Civil register: {Problem}")]
    private static partial void LogUnreadable(ILogger logger, string problem);

    [LoggerMessage(Level = LogLevel.Information, Message = "Civil register seed file: {Added} added, {Held} already there, {Refused} refused")]
    private static partial void LogSeeded(ILogger logger, int added, int held, int refused);
}
