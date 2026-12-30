using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Amazon.Runtime;
using Amazon.S3;
using Npgsql;

namespace Vnti.Simulation.Api;

/// <summary>ADR-091: settings of the test data page. Local stack only; removed before a real deployment (O69).</summary>
public sealed class TestDataOptions
{
    public bool Enabled { get; set; }

    /// <summary>The PostgreSQL server of the local stack, as the owner of every country's databases; the database name is ignored.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    public string? PasswordFile { get; set; }

    /// <summary>Names of the profile databases; the first group is the country.</summary>
    public string VaultPattern { get; set; } = "^vnti_vault_([a-z]{2})$";

    /// <summary>Names of the case databases; the first group is the country.</summary>
    public string NodePattern { get; set; } = "^vnti_node_([a-z]{2})$";

    /// <summary>Empty: documents are kept in the databases only.</summary>
    public string? ObjectStorageUrl { get; set; }

    /// <summary>Bucket names are this, then "home-" or "node-" and the country (ADR-058).</summary>
    public string BucketPrefix { get; set; } = "vnti-";

    public string? AccessKeyFile { get; set; }

    public string? SecretKeyFile { get; set; }
}

public sealed record TestAccount(string Email, IReadOnlyList<string> HomeCountries, DateTime CreatedAt, long Applications);

/// <summary>What one database holds of the traveller: rows per table, and the stored files.</summary>
public sealed record TestDataFound(string Country, string Store, IReadOnlyDictionary<string, int> Rows, int Files);

public sealed record TestDataDeleted(IReadOnlyList<TestDataFound> Found, int FilesLeft);

/// <summary>
/// ADR-091: deletes a traveller with everything the local stack holds about them, in the home country and in every
/// destination, so that the same person can register again. The product has no such function: cases are always kept
/// (ADR-089). The rows are found by following the foreign keys from the account and from the cases, so a table added later
/// is included by itself. The audit log stays, because a missing line breaks its chain.
/// </summary>
public sealed partial class TestData(TestDataOptions options, ILogger<TestData> logger)
{
    private sealed record Database(string Name, string Country);

    private sealed record ForeignKey(string Child, string ChildColumn, string Parent, string ParentColumn);

    private sealed record Closure(Dictionary<string, HashSet<string>> Rows, List<string> Files);

    private sealed record Person(List<Guid> Drafts, List<string> Subjects, List<string> Marks);

    public async Task<IReadOnlyList<TestAccount>> AccountsAsync(CancellationToken ct)
    {
        var found = new List<(string Email, string Country, DateTime CreatedAt, long Applications)>();
        foreach (var vault in await DatabasesAsync(options.VaultPattern, ct))
        {
            await using var connection = await OpenAsync(vault.Name, ct);
            await using var command = new NpgsqlCommand("""
                SELECT lower(a.email), a.created_at, (SELECT count(*) FROM destination_draft d JOIN traveller t ON t.id = d.traveller_id WHERE t.account_id = a.id)
                FROM user_account a
                """, connection);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                found.Add((reader.GetString(0), vault.Country, reader.GetDateTime(1), reader.GetInt64(2)));
            }
        }

        return [.. found.GroupBy(f => f.Email, StringComparer.Ordinal)
            .Select(g => new TestAccount(g.Key, [.. g.Select(f => f.Country).Order(StringComparer.Ordinal)], g.Max(f => f.CreatedAt), g.Sum(f => f.Applications)))
            .OrderByDescending(a => a.CreatedAt)];
    }

    public async Task<IReadOnlyList<TestDataFound>> FindAsync(string email, CancellationToken ct) => (await RunAsync(email, delete: false, ct)).Found;

    /// <summary>Destinations first and the home last: when one fails, the account is still there and the page can be used again.</summary>
    public async Task<TestDataDeleted> DeleteAsync(string email, CancellationToken ct)
    {
        var result = await RunAsync(email, delete: true, ct);
        LogDeleted(logger, result.Found.Sum(f => f.Rows.Values.Sum()), result.Found.Count, result.FilesLeft);
        return result;
    }

    private async Task<TestDataDeleted> RunAsync(string email, bool delete, CancellationToken ct)
    {
        var address = email.Trim().ToLowerInvariant();
        var vaults = await DatabasesAsync(options.VaultPattern, ct);
        var nodes = await DatabasesAsync(options.NodePattern, ct);
        var person = new Person([], [], [address]);
        foreach (var vault in vaults)
        {
            await using var connection = await OpenAsync(vault.Name, ct);
            var drafts = await ListAsync<Guid>(connection, "SELECT d.id FROM destination_draft d JOIN traveller t ON t.id = d.traveller_id JOIN user_account a ON a.id = t.account_id WHERE lower(a.email) = @p", address, ct);
            var subjects = await ListAsync<string>(connection, "SELECT m.subject_id FROM subject_mapping m JOIN traveller t ON t.id = m.traveller_id JOIN user_account a ON a.id = t.account_id WHERE lower(a.email) = @p", address, ct);
            person.Drafts.AddRange(drafts);
            person.Subjects.AddRange(subjects);
        }

        person.Marks.AddRange(person.Drafts.Select(d => d.ToString()));
        person.Marks.AddRange(person.Subjects);
        var found = new List<TestDataFound>();
        var filesLeft = 0;
        foreach (var (database, store) in nodes.Select(n => (n, "node")).Concat(vaults.Select(v => (v, "home"))))
        {
            await using var connection = await OpenAsync(database.Name, ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            var closure = await FollowAsync(connection, await RootsAsync(connection, store, address, person, ct), delete, ct);
            if (closure.Rows.Count == 0)
            {
                continue;
            }

            if (delete)
            {
                // Decisions, case events and payments are protected against deletion by triggers. This switches triggers off for
                // this transaction only; the foreign keys were all followed above, so no row is left without its parent.
                await ExecuteAsync(connection, "SET LOCAL session_replication_role = 'replica'", ct);
                foreach (var (table, rows) in closure.Rows)
                {
                    await using var command = new NpgsqlCommand($"DELETE FROM {table} WHERE ctid = ANY(@rows::tid[])", connection);
                    command.Parameters.AddWithValue("rows", rows.ToArray());
                    await command.ExecuteNonQueryAsync(ct);
                }

                await transaction.CommitAsync(ct);
                filesLeft += await DeleteFilesAsync($"{options.BucketPrefix}{store}-{database.Country}", closure.Files, ct);
            }

            found.Add(new TestDataFound(database.Country.ToUpperInvariant(), store, closure.Rows.ToDictionary(r => r.Key, r => r.Value.Count, StringComparer.Ordinal), closure.Files.Count));
        }

        return new TestDataDeleted(found, filesLeft);
    }

    /// <summary>The account in a home, or the traveller's cases and requests in a country, and the messages about them.</summary>
    private static async Task<List<(string Table, string Where, object Value)>> RootsAsync(NpgsqlConnection connection, string store, string address, Person person, CancellationToken ct)
    {
        var roots = new List<(string, string, object)>
        {
            ("outbox_message", "payload_json LIKE ANY(@p)", person.Marks.Select(m => $"%{m.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal)}%").ToArray()),
        };
        if (store == "home")
        {
            roots.Add(("user_account", "lower(email) = @p", address));
            return roots;
        }

        // Every table that names the person by the country's own subject id or by the home's application id.
        foreach (var (column, value) in new (string, object)[] { ("subject_id", person.Subjects.ToArray()), ("home_draft_id", person.Drafts.ToArray()) })
        {
            var tables = await ListAsync<string>(connection, "SELECT c.table_name::text FROM information_schema.columns c JOIN information_schema.tables t USING (table_schema, table_name) WHERE c.table_schema = 'public' AND t.table_type = 'BASE TABLE' AND c.column_name = @p", column, ct);
            roots.AddRange(tables.Select(t => (t, $"{column} = ANY(@p)", value)));
        }

        return roots;
    }

    /// <summary>Follows the foreign keys from the roots until nothing new is found. Locked rows cannot get new children before the commit.</summary>
    private static async Task<Closure> FollowAsync(NpgsqlConnection connection, List<(string Table, string Where, object Value)> roots, bool lockRows, CancellationToken ct)
    {
        var keys = await ForeignKeysAsync(connection, ct);
        var closure = new Closure(new Dictionary<string, HashSet<string>>(StringComparer.Ordinal), []);
        var pending = new Queue<(string Table, string[] Rows)>();
        var suffix = lockRows ? " FOR UPDATE" : string.Empty;

        async Task AddAsync(string table, string where, object value)
        {
            await using var command = new NpgsqlCommand($"SELECT ctid::text FROM {table} WHERE {where}{suffix}", connection);
            command.Parameters.AddWithValue("p", value);
            var known = closure.Rows.GetValueOrDefault(table) ?? [];
            var fresh = (await ReadAsync<string>(command, ct)).Where(known.Add).ToArray();
            if (fresh.Length > 0)
            {
                closure.Rows[table] = known;
                pending.Enqueue((table, fresh));
            }
        }

        foreach (var (table, where, value) in roots)
        {
            await AddAsync(table, where, value);
        }

        while (pending.TryDequeue(out var step))
        {
            foreach (var key in keys.Where(k => k.Parent == step.Table))
            {
                await AddAsync(key.Child, $"{key.ChildColumn} IN (SELECT {key.ParentColumn} FROM {key.Parent} WHERE ctid = ANY(@p::tid[]))", step.Rows);
            }
        }

        var withFiles = await ListAsync<string>(connection, "SELECT table_name::text FROM information_schema.columns WHERE table_schema = 'public' AND column_name = @p", "content_key", ct);
        foreach (var table in withFiles.Where(closure.Rows.ContainsKey))
        {
            await using var command = new NpgsqlCommand($"SELECT content_key FROM {table} WHERE content_key IS NOT NULL AND ctid = ANY(@rows::tid[])", connection);
            command.Parameters.AddWithValue("rows", closure.Rows[table].ToArray());
            closure.Files.AddRange(await ReadAsync<string>(command, ct));
        }

        return closure;
    }

    private static async Task<List<ForeignKey>> ForeignKeysAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            SELECT child.relname::text, ca.attname::text, parent.relname::text, pa.attname::text
            FROM pg_constraint c
            JOIN pg_class child ON child.oid = c.conrelid
            JOIN pg_class parent ON parent.oid = c.confrelid
            JOIN pg_attribute ca ON ca.attrelid = c.conrelid AND ca.attnum = c.conkey[1]
            JOIN pg_attribute pa ON pa.attrelid = c.confrelid AND pa.attnum = c.confkey[1]
            WHERE c.contype = 'f' AND c.connamespace = 'public'::regnamespace
            """, connection);
        var keys = new List<ForeignKey>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            keys.Add(new ForeignKey(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }

        return keys;
    }

    /// <summary>The rows are gone by now, so a file that cannot be removed is counted and named in the log, not an error.</summary>
    private async Task<int> DeleteFilesAsync(string bucket, List<string> keys, CancellationToken ct)
    {
        if (keys.Count == 0 || string.IsNullOrWhiteSpace(options.ObjectStorageUrl))
        {
            return keys.Count;
        }

        using var client = new AmazonS3Client(
            new BasicAWSCredentials(await SecretAsync(options.AccessKeyFile, ct), await SecretAsync(options.SecretKeyFile, ct)),
            new AmazonS3Config { ServiceURL = options.ObjectStorageUrl, ForcePathStyle = true, UseHttp = options.ObjectStorageUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase), AuthenticationRegion = "us-east-1" });
        var left = 0;
        foreach (var key in keys)
        {
            try
            {
                await client.DeleteObjectAsync(bucket, key, ct);
            }
            catch (Exception e) when (e is AmazonClientException or HttpRequestException)
            {
                left++;
                LogFileLeft(logger, e, bucket, key);
            }
        }

        return left;
    }

    private async Task<List<Database>> DatabasesAsync(string pattern, CancellationToken ct)
    {
        await using var connection = await OpenAsync("postgres", ct);
        var names = await ListAsync<string>(connection, "SELECT datname::text FROM pg_database WHERE datname ~ @p ORDER BY datname", pattern, ct);
        return [.. names.Select(n => new Database(n, Regex.Match(n, pattern, RegexOptions.None, TimeSpan.FromSeconds(1)).Groups[1].Value))];
    }

    private async Task<NpgsqlConnection> OpenAsync(string database, CancellationToken ct)
    {
        // No pool: the page is used rarely and every country's database would keep a connection.
        var settings = new NpgsqlConnectionStringBuilder(options.ConnectionString) { Database = database, Pooling = false };
        if (!string.IsNullOrWhiteSpace(options.PasswordFile))
        {
            settings.Password = await SecretAsync(options.PasswordFile, ct);
        }

        var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(ct);
        await ExecuteAsync(connection, "SET lock_timeout = '15s'", ct);
        return connection;
    }

    private static async Task<string> SecretAsync(string? file, CancellationToken ct) => string.IsNullOrWhiteSpace(file) ? string.Empty : (await File.ReadAllTextAsync(file, ct)).Trim();

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<List<T>> ListAsync<T>(NpgsqlConnection connection, string sql, object value, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("p", value);
        return await ReadAsync<T>(command, ct);
    }

    private static async Task<List<T>> ReadAsync<T>(NpgsqlCommand command, CancellationToken ct)
    {
        var values = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            values.Add(reader.GetFieldValue<T>(0));
        }

        return values;
    }

    [LoggerMessage(LogLevel.Information, "Test data page: deleted {Rows} rows of one traveller in {Databases} databases, {FilesLeft} stored files left")]
    private static partial void LogDeleted(ILogger logger, int rows, int databases, int filesLeft);

    [LoggerMessage(LogLevel.Warning, "Test data page: could not remove the stored file {Key} in {Bucket}")]
    private static partial void LogFileLeft(ILogger logger, Exception exception, string bucket, string key);
}

public static class TestDataEndpoints
{
    /// <summary>What a tester wants to see by name; the other tables count as "other records".</summary>
    private static readonly (string Label, string[] Tables)[] Groups =
    [
        ("account", ["user_account"]),
        ("profile", ["traveller"]),
        ("passport", ["travel_document"]),
        ("application", ["destination_application"]),
        ("decision", ["decision"]),
        ("authorisation", ["authorisation"]),
        ("trip", ["traveller_trip", "trip_check"]),
        ("entry right", ["traveller_entry_right", "entry_right"]),
        ("payment", ["payment_order"]),
        ("card", ["traveller_card"]),
        ("file", ["traveller_attachment", "case_attachment", "financial_document"]),
        ("booking", ["passenger_booking"]),
        ("airline event", ["airline_event"]),
        ("border crossing", ["movement_event"]),
    ];

    public static WebApplicationBuilder AddTestData(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection("Simulator:TestData").Get<TestDataOptions>() ?? new TestDataOptions();
        if (options.Enabled && !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
        {
            throw new InvalidOperationException("Simulator:TestData:Enabled deletes travellers and works in Development only (ADR-091).");
        }

        builder.Services.AddSingleton(options).AddSingleton<TestData>();
        return builder;
    }

    public static void MapTestData(this WebApplication app)
    {
        if (!app.Services.GetRequiredService<TestDataOptions>().Enabled)
        {
            return;
        }

        app.MapGet("/test-data", async (string? email, string? deleted, int? left, TestData data, CancellationToken ct) =>
            Html(string.IsNullOrWhiteSpace(email) ? await ListAsync(data, deleted, left ?? 0, ct) : await ConfirmAsync(data, email, ct)));
        app.MapPost("/test-data/delete", async (HttpRequest http, TestData data, CancellationToken ct) =>
        {
            // The page has no sign-in: only its own form may delete, not a form on another site.
            if (http.Headers.Origin.ToString() is { Length: > 0 } origin && !(Uri.TryCreate(origin, UriKind.Absolute, out var from) && from.Authority == http.Host.Value))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            var form = await http.ReadFormAsync(ct);
            var email = form["email"].ToString();
            if (string.IsNullOrWhiteSpace(email))
            {
                return Results.BadRequest(new { error = "email is required" });
            }

            var result = await data.DeleteAsync(email, ct);
            return Results.Redirect(string.Create(CultureInfo.InvariantCulture, $"/test-data?deleted={Uri.EscapeDataString(result.Found.Count == 0 ? "-" : email.Trim())}&left={result.FilesLeft}"));
        });
    }

    private static IResult Html(string body) => Results.Content(SimUi.Page("Test data", "Test data", "#b91c1c", body), "text/html");

    private static async Task<string> ListAsync(TestData data, string? deleted, int left, CancellationToken ct)
    {
        var message = deleted switch
        {
            null => string.Empty,
            "-" => "<div class=\"alert info\">Nothing was found for this e-mail address.</div>",
            _ => $"<div class=\"alert ok\">{SimUi.E(deleted)} is deleted. The same e-mail address and passport can register again.{(left > 0 ? string.Create(CultureInfo.InvariantCulture, $" {left} stored files could not be removed; see the log of the simulators.") : string.Empty)}</div>",
        };
        var rows = new StringBuilder();
        foreach (var account in await data.AccountsAsync(ct))
        {
            rows.Append(CultureInfo.InvariantCulture, $"<tr><td><strong>{SimUi.E(account.Email)}</strong></td><td>{SimUi.E(string.Join(", ", account.HomeCountries.Select(SimUi.CountryName)))}</td><td>{account.Applications}</td><td>{account.CreatedAt:yyyy-MM-dd HH:mm} UTC</td><td style=\"text-align:right\"><a class=\"btn sm ghost\" href=\"/test-data?email={Uri.EscapeDataString(account.Email)}\">Show and delete</a></td></tr>");
        }

        return $"""
            <h1>Test data</h1>
            <p class="lead">Delete a traveller with everything, to test the registration again with the same person. Only on a local test stack.</p>
            {message}
            {(rows.Length == 0 ? "<div class=\"card empty\">No traveller has registered yet.</div>" : $"<div class=\"tbl\"><table class=\"t\"><thead><tr><th>E-mail</th><th>Profile held by</th><th>Countries applied to</th><th>Registered</th><th></th></tr></thead><tbody>{rows}</tbody></table></div>")}
            """;
    }

    private static async Task<string> ConfirmAsync(TestData data, string email, CancellationToken ct)
    {
        var found = await data.FindAsync(email, ct);
        if (found.Count == 0)
        {
            return "<h1>Test data</h1><div class=\"alert info\">Nothing was found for this e-mail address.</div><a class=\"btn ghost\" href=\"/test-data\">Back</a>";
        }

        var rows = new StringBuilder();
        foreach (var country in found.GroupBy(f => f.Country).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var counts = Groups.Select(g => (g.Label, Count: country.Sum(f => g.Tables.Sum(t => f.Rows.GetValueOrDefault(t))))).Where(g => g.Count > 0).ToList();
            var other = country.Sum(f => f.Rows.Values.Sum()) - counts.Sum(c => c.Count);
            var pills = string.Concat(counts.Append(("other record", other)).Where(c => c.Item2 > 0).Select(c => string.Create(CultureInfo.InvariantCulture, $"<span class=\"pill\">{c.Item2} {c.Item1}{(c.Item2 == 1 ? string.Empty : "s")}</span> ")));
            rows.Append(CultureInfo.InvariantCulture, $"<tr><td><strong>{SimUi.E(SimUi.CountryName(country.Key))}</strong></td><td>{pills}</td></tr>");
        }

        return $"""
            <h1>Delete {SimUi.E(email.Trim())}?</h1>
            <p class="lead">This cannot be undone. Sign out in the app and the web portal first.</p>
            <div class="tbl"><table class="t"><thead><tr><th>Country</th><th>Will be deleted</th></tr></thead><tbody>{rows}</tbody></table></div>
            <div class="alert info" style="margin-top:16px">Kept: the person on the Jordan register, the CSCA and CRL, and the audit log.</div>
            <form method="post" action="/test-data/delete" style="display:flex;gap:10px">
              <input type="hidden" name="email" value="{SimUi.E(email.Trim())}">
              <button class="btn danger">Delete everything</button><a class="btn ghost" href="/test-data">Cancel</a>
            </form>
            """;
    }
}
