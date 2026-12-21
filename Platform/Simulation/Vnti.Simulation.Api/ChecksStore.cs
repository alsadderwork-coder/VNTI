using System.Collections.Concurrent;
using Npgsql;

namespace Vnti.Simulation.Api;

// Simulated watchlists and stolen documents (Checks page). Synthetic records only, entered by hand on a local or demo
// stack. Scope follows the real systems: the UN sanctions list and INTERPOL's SLTD are one list each, shared by every
// country (a country only queries SLTD through its own NCB); a national watchlist belongs to one country and hits only there.

public static class CheckLists
{
    public const string Un = "UN";
    public const string National = "NATIONAL";
    public const string Match = "match";
    public const string Review = "review";

    /// <summary>The header a Business adapter sends to the simulators (and only to them) to say which country asks.</summary>
    public const string CountryHeader = "X-Vnti-Country";

    public static string Normalise(string? value) => string.Join(' ', (value ?? string.Empty).Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public static string DocumentKey(string? number) => new((number ?? string.Empty).ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());

    /// <summary>The asking country from the header (alpha-2), or null when the caller did not say.</summary>
    public static string? CountryOf(HttpRequest request) =>
        request.Headers[CountryHeader].ToString().Trim().ToUpperInvariant() is { Length: 2 } code && code.All(char.IsAsciiLetterUpper) ? code : null;
}

/// <summary>A document reported stolen or lost (SLTD). <see cref="ReportedBy"/> is the alpha-2 code of the NCB that reported it.</summary>
public sealed record StolenDocument(Guid Id, string IssuingCountry, string Number, string Status, DateOnly ReportedOn, string ReportedBy, DateTimeOffset CreatedAt);

/// <summary>
/// A watchlist entry. <see cref="Country"/> is null for the shared UN list, else the alpha-2 code of the country whose
/// national list holds it. A null given name or date of birth matches any.
/// </summary>
public sealed record WatchEntry(Guid Id, string? Country, string List, string Surname, string? GivenNames, DateOnly? DateOfBirth, string? Nationality, string Decision, string Reason, DateTimeOffset CreatedAt);

/// <summary>What a list looks like at the moment of a query: its edition changes with every addition or removal.</summary>
public sealed record ListEdition(string Edition, int Count);

public interface IChecksStore
{
    Task InitialiseAsync(CancellationToken ct);

    Task<IReadOnlyList<StolenDocument>> StolenAsync(CancellationToken ct);

    Task AddStolenAsync(StolenDocument document, CancellationToken ct);

    Task DeleteStolenAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<WatchEntry>> WatchAsync(CancellationToken ct);

    Task AddWatchAsync(WatchEntry entry, CancellationToken ct);

    Task DeleteWatchAsync(Guid id, CancellationToken ct);
}

/// <summary>Matching and editions over the stored records; the same rules for every country's simulated service.</summary>
public static class CheckMatcher
{
    /// <summary>Entries of the UN list and of <paramref name="country"/>'s national list that match the person.</summary>
    public static IReadOnlyList<WatchEntry> Match(IReadOnlyList<WatchEntry> entries, string? country, string? givenNames, string? surname, DateOnly? dateOfBirth)
    {
        var family = CheckLists.Normalise(surname);
        var given = CheckLists.Normalise(givenNames);
        return entries.Where(e =>
                (e.Country is null || (country is not null && string.Equals(e.Country, country, StringComparison.OrdinalIgnoreCase)))
                && family.Length > 0 && CheckLists.Normalise(e.Surname) == family
                && (e.GivenNames is null || CheckLists.Normalise(e.GivenNames) == given)
                && (e.DateOfBirth is null || e.DateOfBirth == dateOfBirth))
            .ToList();
    }

    public static StolenDocument? Stolen(IReadOnlyList<StolenDocument> documents, string? issuingCountry, string? number)
    {
        var key = CheckLists.DocumentKey(number);
        return key.Length == 0 ? null : documents.FirstOrDefault(d => CheckLists.DocumentKey(d.Number) == key && string.Equals(d.IssuingCountry, issuingCountry, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The edition of the UN list (country null) or of one country's national list, built on a base edition.</summary>
    public static ListEdition Edition(IReadOnlyList<WatchEntry> entries, string? country, string baseEdition)
    {
        var held = entries.Where(e => country is null ? e.Country is null : string.Equals(e.Country, country, StringComparison.OrdinalIgnoreCase)).ToList();
        return held.Count == 0 ? new ListEdition(baseEdition, 0) : new ListEdition($"{baseEdition}+{held.Count}.{held.Max(e => e.CreatedAt):MMddHHmmss}", held.Count);
    }
}

/// <summary>Per-country service switches and the recent query log. In memory: they describe this run of the simulators.</summary>
public sealed class ChecksState
{
    public const int LogSize = 300;
    public const string Screening = "screening";
    public const string Sltd = "sltd";

    private readonly ConcurrentDictionary<string, bool> _down = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<CheckLogEntry> _log = new();

    public bool IsDown(string? country, string service) => country is not null && _down.TryGetValue($"{country}/{service}", out var down) && down;

    public bool Toggle(string country, string service) => _down.AddOrUpdate($"{country}/{service}", true, (_, down) => !down);

    public void Log(CheckLogEntry entry)
    {
        _log.Enqueue(entry);
        while (_log.Count > LogSize && _log.TryDequeue(out _))
        {
        }
    }

    public IReadOnlyList<CheckLogEntry> LogFor(string? country) =>
        _log.Where(e => country is null || string.Equals(e.Country, country, StringComparison.OrdinalIgnoreCase)).Reverse().ToList();
}

/// <summary>One query a simulated check service answered. Subject holds the surname or a masked document number only.</summary>
public sealed record CheckLogEntry(DateTimeOffset At, string? Country, string Service, string Subject, string Result, string? Reference);

/// <summary>Kept in memory (tests, or a stack without a database for the simulators).</summary>
public sealed class InMemoryChecksStore : IChecksStore
{
    private readonly ConcurrentDictionary<Guid, StolenDocument> _stolen = new();
    private readonly ConcurrentDictionary<Guid, WatchEntry> _watch = new();

    public Task InitialiseAsync(CancellationToken ct) => Task.CompletedTask;

    public Task<IReadOnlyList<StolenDocument>> StolenAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<StolenDocument>>([.. _stolen.Values.OrderBy(d => d.CreatedAt)]);

    public Task AddStolenAsync(StolenDocument document, CancellationToken ct)
    {
        _stolen[document.Id] = document;
        return Task.CompletedTask;
    }

    public Task DeleteStolenAsync(Guid id, CancellationToken ct)
    {
        _stolen.TryRemove(id, out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<WatchEntry>> WatchAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<WatchEntry>>([.. _watch.Values.OrderBy(e => e.CreatedAt)]);

    public Task AddWatchAsync(WatchEntry entry, CancellationToken ct)
    {
        _watch[entry.Id] = entry;
        return Task.CompletedTask;
    }

    public Task DeleteWatchAsync(Guid id, CancellationToken ct)
    {
        _watch.TryRemove(id, out _);
        return Task.CompletedTask;
    }
}

/// <summary>Kept in the simulators' own PostgreSQL database (vnti_simulation on the local stack), so entries survive a restart.</summary>
public sealed class PostgresChecksStore(string connectionString) : IChecksStore
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS sim_stolen_document (
            id uuid PRIMARY KEY,
            issuing_country text NOT NULL,
            number text NOT NULL,
            status text NOT NULL,
            reported_on date NOT NULL,
            reported_by text NOT NULL,
            created_at timestamptz NOT NULL);
        CREATE TABLE IF NOT EXISTS sim_watch_entry (
            id uuid PRIMARY KEY,
            country text NULL,
            list text NOT NULL,
            surname text NOT NULL,
            given_names text NULL,
            date_of_birth date NULL,
            nationality text NULL,
            decision text NOT NULL,
            reason text NOT NULL,
            created_at timestamptz NOT NULL);
        """;

    public async Task InitialiseAsync(CancellationToken ct)
    {
        await SimulatorDatabase.EnsureAsync(connectionString, ct);
        await using var connection = await OpenAsync(ct);
        await using var schema = new NpgsqlCommand(Schema, connection);
        await schema.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<StolenDocument>> StolenAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT id, issuing_country, number, status, reported_on, reported_by, created_at FROM sim_stolen_document ORDER BY created_at", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var found = new List<StolenDocument>();
        while (await reader.ReadAsync(ct))
        {
            found.Add(new StolenDocument(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateOnly>(4), reader.GetString(5), reader.GetFieldValue<DateTimeOffset>(6)));
        }

        return found;
    }

    public async Task AddStolenAsync(StolenDocument document, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("INSERT INTO sim_stolen_document (id, issuing_country, number, status, reported_on, reported_by, created_at) VALUES (@id, @issuer, @number, @status, @reported, @by, @created)", connection);
        command.Parameters.AddWithValue("id", document.Id);
        command.Parameters.AddWithValue("issuer", document.IssuingCountry);
        command.Parameters.AddWithValue("number", document.Number);
        command.Parameters.AddWithValue("status", document.Status);
        command.Parameters.AddWithValue("reported", document.ReportedOn);
        command.Parameters.AddWithValue("by", document.ReportedBy);
        command.Parameters.AddWithValue("created", document.CreatedAt);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteStolenAsync(Guid id, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("DELETE FROM sim_stolen_document WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<WatchEntry>> WatchAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT id, country, list, surname, given_names, date_of_birth, nationality, decision, reason, created_at FROM sim_watch_entry ORDER BY created_at", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var found = new List<WatchEntry>();
        while (await reader.ReadAsync(ct))
        {
            found.Add(new WatchEntry(
                reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetFieldValue<DateOnly>(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetString(7), reader.GetString(8), reader.GetFieldValue<DateTimeOffset>(9)));
        }

        return found;
    }

    public async Task AddWatchAsync(WatchEntry entry, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO sim_watch_entry (id, country, list, surname, given_names, date_of_birth, nationality, decision, reason, created_at)
            VALUES (@id, @country, @list, @surname, @given, @dob, @nationality, @decision, @reason, @created)
            """, connection);
        command.Parameters.AddWithValue("id", entry.Id);
        command.Parameters.AddWithValue("country", (object?)entry.Country ?? DBNull.Value);
        command.Parameters.AddWithValue("list", entry.List);
        command.Parameters.AddWithValue("surname", entry.Surname);
        command.Parameters.AddWithValue("given", (object?)entry.GivenNames ?? DBNull.Value);
        command.Parameters.Add(new NpgsqlParameter<DateOnly?>("dob", entry.DateOfBirth) { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Date });
        command.Parameters.AddWithValue("nationality", (object?)entry.Nationality ?? DBNull.Value);
        command.Parameters.AddWithValue("decision", entry.Decision);
        command.Parameters.AddWithValue("reason", entry.Reason);
        command.Parameters.AddWithValue("created", entry.CreatedAt);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteWatchAsync(Guid id, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("DELETE FROM sim_watch_entry WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }
}

/// <summary>Creates the simulators' database when it is missing (shared by the civil register and the checks store).</summary>
public static class SimulatorDatabase
{
    public static async Task EnsureAsync(string connectionString, CancellationToken ct)
    {
        var name = new NpgsqlConnectionStringBuilder(connectionString).Database ?? throw new InvalidOperationException("The simulator connection string names no database.");
        if (!name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
        {
            throw new InvalidOperationException("The simulator database name may hold only lower-case letters, digits and underscores.");
        }

        await using var maintenance = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres", Pooling = false }.ConnectionString);
        await maintenance.OpenAsync(ct);
        await using var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", maintenance);
        exists.Parameters.AddWithValue("name", name);
        if (await exists.ExecuteScalarAsync(ct) is null)
        {
            // CREATE DATABASE takes no parameters; the name is checked above and quoted.
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", maintenance);
            try
            {
                await create.ExecuteNonQueryAsync(ct);
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.DuplicateDatabase)
            {
                // Created meanwhile by the civil register's start-up.
            }
        }
    }
}
