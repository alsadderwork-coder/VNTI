using System.Collections.Concurrent;
using System.Formats.Asn1;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Npgsql;

namespace Vnti.Simulation.Api;

/// <summary>
/// Simulated civil register and passport PKD of one member country (ADR-050, Jordan only in the pilot): the person
/// records a national civil ID provider would hold, with a reference photo, and the CSCA certificates and CRLs the
/// country supplies. The KYC simulator checks a passport of that country against the register, and the trust material
/// endpoint serves the uploaded CSCA certificates, so a real passport can be checked end to end on a local stack.
/// Whatever is uploaded stays in this simulator's database; nothing here is committed. People may be
/// loaded at start from a git-ignored file on the same computer (<see cref="CivilRegisterSeed"/>).
/// </summary>
public sealed class CivilRegisterOptions
{
    /// <summary>Doc 9303 code of the country whose register this is.</summary>
    public string Country { get; set; } = "JOR";

    /// <summary>Shows the register and PKD pages and serves the uploaded trust material.</summary>
    public bool Enabled { get; set; }

    /// <summary>KYC of a passport of <see cref="Country"/> needs a matching register record (off: the old synthetic behaviour).</summary>
    public bool Enforce { get; set; }

    /// <summary>PostgreSQL database of the register (created when missing). Empty: kept in memory until restart.</summary>
    public string? ConnectionString { get; set; }

    /// <summary>JSON file with people to put on the register at start; nothing happens when it does not exist.</summary>
    public string? SeedFile { get; set; }

    public const int MaxPhotoBytes = 2 * 1024 * 1024;
    public const int MaxPkdBytes = 20 * 1024 * 1024;
}

public sealed record CivilPerson(
    Guid Id, string NationalNumber, string GivenNames, string Surname, DateOnly DateOfBirth, string Sex,
    string PassportNumber, DateOnly PassportExpiry, bool HasPhoto, bool Synthetic, DateTimeOffset CreatedAt);

public sealed record PkdCertificate(string Thumbprint, string Subject, DateTimeOffset NotBefore, DateTimeOffset NotAfter, byte[] Der, string Source, DateTimeOffset UploadedAt);

public sealed record PkdCrl(string CscaThumbprint, byte[] Der, DateTimeOffset ThisUpdate, DateTimeOffset? NextUpdate, DateTimeOffset UploadedAt);

public interface ICivilRegisterStore
{
    Task InitialiseAsync(CancellationToken ct);

    Task<IReadOnlyList<CivilPerson>> PeopleAsync(CancellationToken ct);

    Task<CivilPerson?> FindByPassportAsync(string passportNumber, CancellationToken ct);

    /// <summary>Adds a person; false when the passport number is already registered.</summary>
    Task<bool> AddAsync(CivilPerson person, byte[]? photo, string? photoType, CancellationToken ct);

    Task DeleteAsync(Guid id, CancellationToken ct);

    Task<(byte[] Photo, string Type)?> PhotoAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<PkdCertificate>> CertificatesAsync(CancellationToken ct);

    /// <summary>Adds a CSCA certificate; false when already held.</summary>
    Task<bool> AddCertificateAsync(PkdCertificate certificate, CancellationToken ct);

    Task DeleteCertificateAsync(string thumbprint, CancellationToken ct);

    Task<IReadOnlyList<PkdCrl>> CrlsAsync(CancellationToken ct);

    /// <summary>Keeps the newest CRL per CSCA; false when the one held is as new or newer.</summary>
    Task<bool> SetCrlAsync(PkdCrl crl, CancellationToken ct);
}

/// <summary>Register kept in memory (tests, or a stack without a database for the simulators).</summary>
public sealed class InMemoryCivilRegisterStore : ICivilRegisterStore
{
    private readonly ConcurrentDictionary<Guid, (CivilPerson Person, byte[]? Photo, string? Type)> _people = new();
    private readonly ConcurrentDictionary<string, PkdCertificate> _certificates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, PkdCrl> _crls = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public Task InitialiseAsync(CancellationToken ct) => Task.CompletedTask;

    public Task<IReadOnlyList<CivilPerson>> PeopleAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CivilPerson>>([.. _people.Values.Select(p => p.Person).OrderBy(p => p.CreatedAt)]);

    public Task<CivilPerson?> FindByPassportAsync(string passportNumber, CancellationToken ct) =>
        Task.FromResult(_people.Values.Select(p => p.Person).FirstOrDefault(p => p.PassportNumber == passportNumber));

    public Task<bool> AddAsync(CivilPerson person, byte[]? photo, string? photoType, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_people.Values.Any(p => p.Person.PassportNumber == person.PassportNumber))
            {
                return Task.FromResult(false);
            }

            _people[person.Id] = (person, photo, photoType);
            return Task.FromResult(true);
        }
    }

    public Task DeleteAsync(Guid id, CancellationToken ct)
    {
        _people.TryRemove(id, out _);
        return Task.CompletedTask;
    }

    public Task<(byte[] Photo, string Type)?> PhotoAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(_people.TryGetValue(id, out var p) && p.Photo is not null ? ((byte[], string)?)(p.Photo, p.Type!) : null);

    public Task<IReadOnlyList<PkdCertificate>> CertificatesAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PkdCertificate>>([.. _certificates.Values.OrderBy(c => c.UploadedAt)]);

    public Task<bool> AddCertificateAsync(PkdCertificate certificate, CancellationToken ct) =>
        Task.FromResult(_certificates.TryAdd(certificate.Thumbprint, certificate));

    public Task DeleteCertificateAsync(string thumbprint, CancellationToken ct)
    {
        _certificates.TryRemove(thumbprint, out _);
        _crls.TryRemove(thumbprint, out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PkdCrl>> CrlsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<PkdCrl>>([.. _crls.Values]);

    public Task<bool> SetCrlAsync(PkdCrl crl, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_crls.TryGetValue(crl.CscaThumbprint, out var held) && held.ThisUpdate >= crl.ThisUpdate)
            {
                return Task.FromResult(false);
            }

            _crls[crl.CscaThumbprint] = crl;
            return Task.FromResult(true);
        }
    }
}

/// <summary>
/// Register in its own PostgreSQL database (local stack): a simulator's own tables, not a VNTI store, so they are
/// created here rather than by the VNTI migrations.
/// </summary>
public sealed class PostgresCivilRegisterStore(string connectionString) : ICivilRegisterStore
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS civil_person (
            id uuid PRIMARY KEY,
            national_number text NOT NULL,
            given_names text NOT NULL,
            surname text NOT NULL,
            date_of_birth date NOT NULL,
            sex text NOT NULL,
            passport_number text NOT NULL UNIQUE,
            passport_expiry date NOT NULL,
            photo bytea NULL,
            photo_type text NULL,
            synthetic boolean NOT NULL,
            created_at timestamptz NOT NULL);
        CREATE TABLE IF NOT EXISTS pkd_certificate (
            thumbprint text PRIMARY KEY,
            subject text NOT NULL,
            not_before timestamptz NOT NULL,
            not_after timestamptz NOT NULL,
            der bytea NOT NULL,
            source text NOT NULL,
            uploaded_at timestamptz NOT NULL);
        CREATE TABLE IF NOT EXISTS pkd_crl (
            csca_thumbprint text PRIMARY KEY REFERENCES pkd_certificate (thumbprint) ON DELETE CASCADE,
            der bytea NOT NULL,
            this_update timestamptz NOT NULL,
            next_update timestamptz NULL,
            uploaded_at timestamptz NOT NULL);
        """;

    private const string PersonColumns = "id, national_number, given_names, surname, date_of_birth, sex, passport_number, passport_expiry, photo IS NOT NULL AS has_photo, synthetic, created_at";

    public async Task InitialiseAsync(CancellationToken ct)
    {
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        var name = target.Database ?? throw new InvalidOperationException("The civil register connection string names no database.");
        if (!name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
        {
            throw new InvalidOperationException("The civil register database name may hold only lower-case letters, digits and underscores.");
        }

        await using (var maintenance = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres", Pooling = false }.ConnectionString))
        {
            await maintenance.OpenAsync(ct);
            await using var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", maintenance);
            exists.Parameters.AddWithValue("name", name);
            if (await exists.ExecuteScalarAsync(ct) is null)
            {
                // CREATE DATABASE takes no parameters; the name is checked above and quoted.
                await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", maintenance);
                await create.ExecuteNonQueryAsync(ct);
            }
        }

        await using var connection = await OpenAsync(ct);
        await using var schema = new NpgsqlCommand(Schema, connection);
        await schema.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<CivilPerson>> PeopleAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand($"SELECT {PersonColumns} FROM civil_person ORDER BY created_at", connection);
        return await ReadPeopleAsync(command, ct);
    }

    public async Task<CivilPerson?> FindByPassportAsync(string passportNumber, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand($"SELECT {PersonColumns} FROM civil_person WHERE passport_number = @number", connection);
        command.Parameters.AddWithValue("number", passportNumber);
        var found = await ReadPeopleAsync(command, ct);
        return found.Count == 0 ? null : found[0];
    }

    public async Task<bool> AddAsync(CivilPerson person, byte[]? photo, string? photoType, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO civil_person (id, national_number, given_names, surname, date_of_birth, sex, passport_number, passport_expiry, photo, photo_type, synthetic, created_at)
            VALUES (@id, @national, @given, @surname, @dob, @sex, @passport, @expiry, @photo, @type, @synthetic, @created)
            ON CONFLICT (passport_number) DO NOTHING
            """, connection);
        command.Parameters.AddWithValue("id", person.Id);
        command.Parameters.AddWithValue("national", person.NationalNumber);
        command.Parameters.AddWithValue("given", person.GivenNames);
        command.Parameters.AddWithValue("surname", person.Surname);
        command.Parameters.AddWithValue("dob", person.DateOfBirth);
        command.Parameters.AddWithValue("sex", person.Sex);
        command.Parameters.AddWithValue("passport", person.PassportNumber);
        command.Parameters.AddWithValue("expiry", person.PassportExpiry);
        command.Parameters.Add(new NpgsqlParameter("photo", NpgsqlTypes.NpgsqlDbType.Bytea) { Value = (object?)photo ?? DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("type", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)photoType ?? DBNull.Value });
        command.Parameters.AddWithValue("synthetic", person.Synthetic);
        command.Parameters.AddWithValue("created", person.CreatedAt);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("DELETE FROM civil_person WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<(byte[] Photo, string Type)?> PhotoAsync(Guid id, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT photo, photo_type FROM civil_person WHERE id = @id AND photo IS NOT NULL", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetFieldValue<byte[]>(0), reader.GetString(1)) : null;
    }

    public async Task<IReadOnlyList<PkdCertificate>> CertificatesAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT thumbprint, subject, not_before, not_after, der, source, uploaded_at FROM pkd_certificate ORDER BY uploaded_at", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var list = new List<PkdCertificate>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(new PkdCertificate(reader.GetString(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2), reader.GetFieldValue<DateTimeOffset>(3), reader.GetFieldValue<byte[]>(4), reader.GetString(5), reader.GetFieldValue<DateTimeOffset>(6)));
        }

        return list;
    }

    public async Task<bool> AddCertificateAsync(PkdCertificate certificate, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO pkd_certificate (thumbprint, subject, not_before, not_after, der, source, uploaded_at)
            VALUES (@thumbprint, @subject, @from, @until, @der, @source, @at) ON CONFLICT (thumbprint) DO NOTHING
            """, connection);
        command.Parameters.AddWithValue("thumbprint", certificate.Thumbprint);
        command.Parameters.AddWithValue("subject", certificate.Subject);
        command.Parameters.AddWithValue("from", certificate.NotBefore);
        command.Parameters.AddWithValue("until", certificate.NotAfter);
        command.Parameters.AddWithValue("der", certificate.Der);
        command.Parameters.AddWithValue("source", certificate.Source);
        command.Parameters.AddWithValue("at", certificate.UploadedAt);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task DeleteCertificateAsync(string thumbprint, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("DELETE FROM pkd_certificate WHERE thumbprint = @thumbprint", connection);
        command.Parameters.AddWithValue("thumbprint", thumbprint);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<PkdCrl>> CrlsAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT csca_thumbprint, der, this_update, next_update, uploaded_at FROM pkd_crl", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var list = new List<PkdCrl>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(new PkdCrl(reader.GetString(0), reader.GetFieldValue<byte[]>(1), reader.GetFieldValue<DateTimeOffset>(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.GetFieldValue<DateTimeOffset>(4)));
        }

        return list;
    }

    public async Task<bool> SetCrlAsync(PkdCrl crl, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO pkd_crl (csca_thumbprint, der, this_update, next_update, uploaded_at)
            VALUES (@thumbprint, @der, @this, @next, @at)
            ON CONFLICT (csca_thumbprint) DO UPDATE SET der = EXCLUDED.der, this_update = EXCLUDED.this_update, next_update = EXCLUDED.next_update, uploaded_at = EXCLUDED.uploaded_at
            WHERE pkd_crl.this_update < EXCLUDED.this_update
            """, connection);
        command.Parameters.AddWithValue("thumbprint", crl.CscaThumbprint);
        command.Parameters.AddWithValue("der", crl.Der);
        command.Parameters.AddWithValue("this", crl.ThisUpdate);
        command.Parameters.Add(new NpgsqlParameter("next", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = (object?)crl.NextUpdate ?? DBNull.Value });
        command.Parameters.AddWithValue("at", crl.UploadedAt);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    private static async Task<IReadOnlyList<CivilPerson>> ReadPeopleAsync(NpgsqlCommand command, CancellationToken ct)
    {
        await using var reader = await command.ExecuteReaderAsync(ct);
        var list = new List<CivilPerson>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(new CivilPerson(
                reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateOnly>(4), reader.GetString(5),
                reader.GetString(6), reader.GetFieldValue<DateOnly>(7), reader.GetBoolean(8), reader.GetBoolean(9), reader.GetFieldValue<DateTimeOffset>(10)));
        }

        return list;
    }
}

/// <summary>What one PKD file held, after filtering to the register's country.</summary>
public sealed record PkdContent(IReadOnlyList<X509Certificate2> Certificates, IReadOnlyList<byte[]> Crls, int SkippedOtherCountries, int SkippedNotCa);

/// <summary>
/// Reads the files a government or the ICAO PKD supplies: a CSCA certificate (PEM or DER), a CRL (PEM or DER), a CSCA
/// Master List (CMS SignedData, Doc 9303 Part 12) or an LDIF download (attributes userCertificate;binary,
/// cACertificate;binary, certificateRevocationList;binary and pkdMasterListContent). The master list signature is not
/// verified here: VNTI's trust store takes each CSCA on its own and records where it came from.
/// </summary>
public static class PkdReader
{
    private const string MasterListContentType = "2.23.136.1.1.2";

    public static PkdContent Read(byte[] file, string alpha2Country)
    {
        var certificates = new List<X509Certificate2>();
        var crls = new List<byte[]>();
        foreach (var der in Objects(file))
        {
            Classify(der, certificates, crls);
        }

        var otherCountries = 0;
        var notCa = 0;
        var kept = new List<X509Certificate2>();
        foreach (var certificate in certificates.DistinctBy(c => c.Thumbprint))
        {
            if (!string.Equals(CountryOf(certificate.SubjectName), alpha2Country, StringComparison.OrdinalIgnoreCase))
            {
                otherCountries++;
                continue;
            }

            if (certificate.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault() is not { CertificateAuthority: true })
            {
                notCa++;
                continue;
            }

            kept.Add(certificate);
        }

        return new PkdContent(kept, crls, otherCountries, notCa);
    }

    public static string Thumbprint(X509Certificate2 certificate) => Convert.ToHexString(SHA256.HashData(certificate.RawData));

    /// <summary>Issuer name and update times of a CRL (TBSCertList, RFC 5280 5.1); the home trust store verifies the signature.</summary>
    public static (X500DistinguishedName Issuer, DateTimeOffset ThisUpdate, DateTimeOffset? NextUpdate) CrlInfo(byte[] der)
    {
        var tbs = new AsnReader(der, AsnEncodingRules.DER).ReadSequence().ReadSequence();
        if (tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Integer))
        {
            tbs.ReadInteger();
        }

        tbs.ReadSequence();
        var issuer = new X500DistinguishedName(tbs.ReadEncodedValue().Span);
        var thisUpdate = ReadTime(tbs);
        DateTimeOffset? nextUpdate = tbs.HasData && (tbs.PeekTag().HasSameClassAndValue(Asn1Tag.UtcTime) || tbs.PeekTag().HasSameClassAndValue(Asn1Tag.GeneralizedTime)) ? ReadTime(tbs) : null;
        return (issuer, thisUpdate, nextUpdate);
    }

    private static DateTimeOffset ReadTime(AsnReader reader) =>
        reader.PeekTag().HasSameClassAndValue(Asn1Tag.UtcTime) ? reader.ReadUtcTime() : reader.ReadGeneralizedTime();

    private static string? CountryOf(X500DistinguishedName name)
    {
        foreach (var rdn in name.EnumerateRelativeDistinguishedNames())
        {
            if (rdn.GetSingleElementType().Value == "2.5.4.6")
            {
                return rdn.GetSingleElementValue();
            }
        }

        return null;
    }

    /// <summary>The DER objects in a file: PEM blocks, LDIF binary attributes, or the whole file as DER.</summary>
    private static IEnumerable<byte[]> Objects(byte[] file)
    {
        var text = LooksLikeText(file) ? Encoding.ASCII.GetString(file) : null;
        if (text is not null && text.Contains("-----BEGIN ", StringComparison.Ordinal))
        {
            foreach (var label in new[] { "CERTIFICATE", "X509 CRL" })
            {
                var marker = $"-----BEGIN {label}-----";
                var at = 0;
                while ((at = text.IndexOf(marker, at, StringComparison.Ordinal)) >= 0)
                {
                    var end = text.IndexOf($"-----END {label}-----", at, StringComparison.Ordinal);
                    if (end < 0)
                    {
                        break;
                    }

                    yield return Convert.FromBase64String(string.Concat(text[(at + marker.Length)..end].Where(c => !char.IsWhiteSpace(c))));
                    at = end;
                }
            }

            yield break;
        }

        if (text is not null && text.Contains("::", StringComparison.Ordinal))
        {
            foreach (var value in LdifBinaryValues(text))
            {
                yield return value;
            }

            yield break;
        }

        yield return file;
    }

    private static IEnumerable<byte[]> LdifBinaryValues(string text)
    {
        string[] attributes = ["usercertificate;binary", "cacertificate;binary", "certificaterevocationlist;binary", "pkdmasterlistcontent"];
        // LDIF folds long lines: a line starting with one space continues the previous one (RFC 2849).
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (raw.StartsWith(' ') && lines.Count > 0)
            {
                lines[^1] += raw[1..];
            }
            else
            {
                lines.Add(raw);
            }
        }

        foreach (var line in lines)
        {
            var separator = line.IndexOf("::", StringComparison.Ordinal);
            if (separator > 0 && attributes.Contains(line[..separator].Trim().ToLowerInvariant()))
            {
                yield return Convert.FromBase64String(line[(separator + 2)..].Trim());
            }
        }
    }

    private static bool LooksLikeText(byte[] file) => file.Length > 0 && file.Take(512).All(b => b is 9 or 10 or 13 or (>= 32 and < 127));

    private static void Classify(byte[] der, List<X509Certificate2> certificates, List<byte[]> crls)
    {
        try
        {
            certificates.Add(X509CertificateLoader.LoadCertificate(der));
            return;
        }
        catch (CryptographicException)
        {
        }

        try
        {
            var signed = new SignedCms();
            signed.Decode(der);
            if (signed.ContentInfo.ContentType.Value == MasterListContentType)
            {
                // CscaMasterList ::= SEQUENCE { version INTEGER, certList SET OF Certificate } (Doc 9303 Part 12).
                var list = new AsnReader(signed.ContentInfo.Content, AsnEncodingRules.BER).ReadSequence();
                list.ReadInteger();
                var set = list.ReadSetOf(skipSortOrderValidation: true);
                while (set.HasData)
                {
                    certificates.Add(X509CertificateLoader.LoadCertificate(set.ReadEncodedValue().Span));
                }
            }

            return;
        }
        catch (CryptographicException)
        {
        }
        catch (AsnContentException)
        {
        }

        try
        {
            CrlInfo(der);
            crls.Add(der);
        }
        catch (AsnContentException)
        {
            throw new InvalidDataException("the file holds no certificate, CRL or CSCA master list that could be read");
        }
    }
}

/// <summary>The register's KYC check of a passport of its country (ADR-050).</summary>
public static class CivilRegisterCheck
{
    /// <param name="Reason">What the evidence reference records; names no detail, because the home service stores it.</param>
    /// <param name="ReasonCode">The reason in the words of the provider contract (EvidenceReasons).</param>
    /// <param name="Detail">For the register page only: which field differs and how.</param>
    public sealed record Outcome(bool Passed, string Reason, bool HasPhoto, Guid? PersonId = null, string? ReasonCode = null, string? Detail = null);

    public static async Task<Outcome?> CheckAsync(CivilRegisterOptions options, ICivilRegisterStore store, KycRequest request, DateOnly today, CancellationToken ct)
    {
        if (!options.Enabled || !options.Enforce || !string.Equals(request.IssuingCountry, options.Country, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var person = await store.FindByPassportAsync(DocumentNumber(request.DocumentNumber), ct);
        if (person is null)
        {
            return new(false, "passport number not on the civil register", false, ReasonCode: "not-on-register", Detail: "This passport number is not on the register. Add the person below.");
        }

        var differences = new List<string>();
        // The same letters in the same order are the same name wherever the fields and spaces fall: several given names and
        // a family name with AL are often split differently. A name that is missing on one side is a difference.
        if (Letters($"{person.GivenNames} {person.Surname}") != Letters($"{request.GivenNames} {request.Surname}"))
        {
            Compare("surname", person.Surname, request.Surname, Letters);
            Compare("given names", person.GivenNames, request.GivenNames, Letters);
        }

        Compare("date of birth", person.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), request.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), v => v);
        if (differences.Count > 0)
        {
            return new(false, "name or date of birth differs from the civil register", person.HasPhoto, ReasonCode: "details-differ", Detail: string.Join("; ", differences));
        }

        return person.PassportExpiry < today
            ? new(false, "the civil register shows the passport expired", person.HasPhoto, ReasonCode: "expired-on-register", Detail: $"The register shows the passport expired on {person.PassportExpiry:yyyy-MM-dd}.")
            : new(true, "matches the civil register", person.HasPhoto, person.Id, Detail: "Number, names and date of birth match.");

        void Compare(string field, string register, string sent, Func<string, string> form)
        {
            if (form(register) != form(sent))
            {
                differences.Add($"{field}: the register has \"{register}\", the profile has \"{Normalise(sent)}\"");
            }
        }
    }

    public static string Normalise(string value) => string.Join(' ', value.Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// A passport number as the register keeps it: letters and digits only. A number typed with a space or a hyphen is the
    /// same passport; it used to be reported as not on the register.
    /// </summary>
    public static string DocumentNumber(string value) => new([.. value.ToUpperInvariant().Where(char.IsAsciiLetterOrDigit)]);

    /// <summary>
    /// The letters of a name for comparison. The machine readable zone (ICAO Doc 9303 Part 3) leaves out apostrophes and
    /// writes a hyphen as a space, so AL-SAMPLE, AL SAMPLE and ALSAMPLE are not different people. Letters must be the same.
    /// </summary>
    private static string Letters(string value) => new([.. value.ToUpperInvariant().Where(char.IsLetterOrDigit)]);
}

/// <summary>One check of the register, for its page. Kept in memory only: the last ones, until the simulator restarts.</summary>
public sealed record RegisterCheck(Guid Id, DateTimeOffset At, KycRequest Request, bool Passed, string Detail);

/// <summary>
/// The latest checks of the register (Ahmad 24 December 2026): "document authenticity failed" alone does not say what to
/// correct, and the traveller is told only the kind of problem. The operator of the demo sees here which field differs.
/// </summary>
public sealed class CivilRegisterLog
{
    private const int Kept = 20;
    private readonly Lock _gate = new();
    private readonly LinkedList<RegisterCheck> _checks = [];

    public void Add(RegisterCheck check)
    {
        lock (_gate)
        {
            _checks.AddFirst(check);
            while (_checks.Count > Kept)
            {
                _checks.RemoveLast();
            }
        }
    }

    public IReadOnlyList<RegisterCheck> Latest()
    {
        lock (_gate)
        {
            return [.. _checks];
        }
    }
}

/// <summary>The register and PKD pages (Jordan only in the pilot) and their JSON reads.</summary>
public static class CivilRegisterEndpoints
{
    public static void MapCivilRegister(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<CivilRegisterOptions>();
        if (!options.Enabled)
        {
            return;
        }

        var path = $"/registry/{options.Country.ToLowerInvariant()}";
        app.MapGet(path, async (ICivilRegisterStore store, CivilRegisterLog log, CivilRegisterSeed seed, string? message, bool? failed, Guid? check, CancellationToken ct) =>
            Results.Content(await RegisterPageAsync(options, store, log.Latest(), seed.Status, check, path, message, failed == true, ct), "text/html"));
        app.MapGet($"{path}/people", async (ICivilRegisterStore store, CancellationToken ct) => Results.Ok(await store.PeopleAsync(ct)));
        app.MapGet($"{path}/seed-file", async (CivilRegisterSeed seed, CancellationToken ct) => Results.File(await seed.ExportAsync(ct), "application/json", "civil-register.json"));
        app.MapGet($"{path}/pkd/certificates", async (ICivilRegisterStore store, CancellationToken ct) =>
            Results.Ok((await store.CertificatesAsync(ct)).Select(c => new { c.Thumbprint, c.Subject, c.NotBefore, c.NotAfter, c.Source, c.UploadedAt })));
        app.MapGet($"{path}/people/{{id:guid}}/photo", async (Guid id, ICivilRegisterStore store, CancellationToken ct) =>
            await store.PhotoAsync(id, ct) is { } photo ? Results.File(photo.Photo, photo.Type) : Results.NotFound());

        app.MapPost($"{path}/people", async (HttpRequest request, ICivilRegisterStore store, TimeProvider time, CancellationToken ct) =>
        {
            if (!SameOrigin(request))
            {
                return Results.StatusCode(403);
            }

            var form = await request.ReadFormAsync(ct);
            var problem = await AddPersonAsync(form, store, time, ct);
            return Results.Redirect(problem is null
                ? $"{path}?message={Uri.EscapeDataString("Person added.")}"
                : $"{path}?failed=true&message={Uri.EscapeDataString($"Not added. {problem}")}");
        });

        app.MapPost($"{path}/people/{{id:guid}}/delete", async (Guid id, HttpRequest request, ICivilRegisterStore store, CancellationToken ct) =>
        {
            if (!SameOrigin(request))
            {
                return Results.StatusCode(403);
            }

            await store.DeleteAsync(id, ct);
            return Results.Redirect($"{path}?message={Uri.EscapeDataString("Person removed.")}");
        });

        app.MapPost($"{path}/pkd", async (HttpRequest request, ICivilRegisterStore store, TimeProvider time, CancellationToken ct) =>
        {
            if (!SameOrigin(request))
            {
                return Results.StatusCode(403);
            }

            var form = await request.ReadFormAsync(ct);
            var message = await UploadPkdAsync(options, form, store, time, ct);
            return Results.Redirect($"{path}?message={Uri.EscapeDataString(message)}");
        });

        app.MapPost($"{path}/pkd/{{thumbprint}}/delete", async (string thumbprint, HttpRequest request, ICivilRegisterStore store, CancellationToken ct) =>
        {
            if (!SameOrigin(request))
            {
                return Results.StatusCode(403);
            }

            await store.DeleteCertificateAsync(thumbprint.ToUpperInvariant(), ct);
            return Results.Redirect($"{path}?message={Uri.EscapeDataString("Certificate removed. Home services that already imported it keep it until an administrator withdraws it.")}");
        });
    }

    /// <summary>The uploaded CSCA certificates with their newest CRL, in the shape of the synthetic trust material.</summary>
    public static async Task<IReadOnlyList<SyntheticTrustMaterial>> TrustMaterialAsync(CivilRegisterOptions options, ICivilRegisterStore store, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            return [];
        }

        var crls = (await store.CrlsAsync(ct)).ToDictionary(c => c.CscaThumbprint, StringComparer.Ordinal);
        return [.. (await store.CertificatesAsync(ct)).Select(c => new SyntheticTrustMaterial(options.Country, Convert.ToBase64String(c.Der), crls.TryGetValue(c.Thumbprint, out var crl) ? Convert.ToBase64String(crl.Der) : null))];
    }

    /// <summary>A synthetic register record for a demo traveller, so the demo data passes the register check.</summary>
    public static CivilPerson Synthetic(string givenNames, string surname, DateOnly dateOfBirth, string passportNumber, DateOnly expiry, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), $"SYN{passportNumber}", CivilRegisterCheck.Normalise(givenNames), CivilRegisterCheck.Normalise(surname), dateOfBirth, "X", CivilRegisterCheck.DocumentNumber(passportNumber), expiry, false, true, now);

    // A form post from another site carries its own Origin; the pages post to themselves only.
    private static bool SameOrigin(HttpRequest request)
    {
        if (!request.Headers.TryGetValue("Origin", out var origin) || string.IsNullOrEmpty(origin))
        {
            return true;
        }

        return Uri.TryCreate(origin.ToString(), UriKind.Absolute, out var uri) && string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string?> AddPersonAsync(IFormCollection form, ICivilRegisterStore store, TimeProvider time, CancellationToken ct)
    {
        byte[]? photo = null;
        if (form.Files.GetFile("photo") is { Length: > 0 } file)
        {
            if (file.Length > CivilRegisterOptions.MaxPhotoBytes)
            {
                return "The photo is larger than 2 MB.";
            }

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            photo = buffer.ToArray();
        }

        string Field(string name) => form[name].ToString();
        return ReadPerson(Field("givenNames"), Field("surname"), Field("nationalNumber"), Field("passportNumber"), Field("sex"), Field("dateOfBirth"), Field("passportExpiry"), photo, time.GetUtcNow(), out var person, out var type) is { } problem
            ? problem
            : await store.AddAsync(person!, photo, type, ct) ? null : "That passport number is already on the register.";
    }

    /// <summary>Checks a person typed on the page or read from the seed file; returns what is wrong, else null.</summary>
    internal static string? ReadPerson(
        string? givenNames, string? familyName, string? nationalNumber, string? passportNumber, string? sexCode, string? dateOfBirth, string? passportExpiry,
        byte[]? photo, DateTimeOffset now, out CivilPerson? person, out string? photoType)
    {
        (person, photoType) = (null, null);
        var given = CivilRegisterCheck.Normalise(givenNames ?? string.Empty);
        var surname = CivilRegisterCheck.Normalise(familyName ?? string.Empty);
        var national = CivilRegisterCheck.Normalise(nationalNumber ?? string.Empty);
        var passport = CivilRegisterCheck.DocumentNumber(passportNumber ?? string.Empty);
        var sex = CivilRegisterCheck.Normalise(sexCode ?? string.Empty);
        if (given.Length is 0 or > 100 || surname.Length is 0 or > 100 || national.Length is 0 or > 20 || passport.Length is < 5 or > 20)
        {
            return "Names, national number and a passport number of 5 to 20 letters or digits are required.";
        }

        if (sex is not ("M" or "F" or "X"))
        {
            return "Sex is M, F or X (Doc 9303).";
        }

        if (!DateOnly.TryParseExact(dateOfBirth, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dob)
            || !DateOnly.TryParseExact(passportExpiry, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiry))
        {
            return "Dates are yyyy-mm-dd.";
        }

        if (photo is not null)
        {
            if (photo.Length > CivilRegisterOptions.MaxPhotoBytes)
            {
                return "The photo is larger than 2 MB.";
            }

            photoType = ImageType(photo);
            if (photoType is null)
            {
                return "The photo must be a JPEG or PNG image.";
            }
        }

        person = new CivilPerson(Guid.CreateVersion7(), national, given, surname, dob, sex, passport, expiry, photo is not null, false, now);
        return null;
    }

    private static async Task<string> UploadPkdAsync(CivilRegisterOptions options, IFormCollection form, ICivilRegisterStore store, TimeProvider time, CancellationToken ct)
    {
        if (form.Files.GetFile("file") is not { Length: > 0 } file)
        {
            return "Choose a file.";
        }

        if (file.Length > CivilRegisterOptions.MaxPkdBytes)
        {
            return "The file is larger than 20 MB.";
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        PkdContent content;
        try
        {
            content = PkdReader.Read(buffer.ToArray(), Alpha2(options.Country));
        }
        catch (Exception e) when (e is InvalidDataException or FormatException or CryptographicException or AsnContentException)
        {
            return $"Not read: {e.Message}.";
        }

        var now = time.GetUtcNow();
        var source = $"{options.Country} PKD upload ({Path.GetExtension(file.FileName).TrimStart('.').ToLowerInvariant() switch { "" => "file", var e => e }}), simulator";
        var added = 0;
        foreach (var certificate in content.Certificates)
        {
            added += await store.AddCertificateAsync(new PkdCertificate(PkdReader.Thumbprint(certificate), certificate.Subject, certificate.NotBefore.ToUniversalTime(), certificate.NotAfter.ToUniversalTime(), certificate.RawData, source, now), ct) ? 1 : 0;
        }

        var held = await store.CertificatesAsync(ct);
        int crlsAdded = 0, crlsUnmatched = 0;
        foreach (var der in content.Crls)
        {
            var info = PkdReader.CrlInfo(der);
            var issuer = held.FirstOrDefault(c => X509CertificateLoader.LoadCertificate(c.Der).SubjectName.RawData.AsSpan().SequenceEqual(info.Issuer.RawData));
            if (issuer is null)
            {
                crlsUnmatched++;
                continue;
            }

            crlsAdded += await store.SetCrlAsync(new PkdCrl(issuer.Thumbprint, der, info.ThisUpdate, info.NextUpdate, now), ct) ? 1 : 0;
        }

        return $"{added} new CSCA certificate(s), {crlsAdded} CRL(s) taken"
            + (crlsUnmatched > 0 ? $", {crlsUnmatched} CRL(s) of a CSCA not held (upload the CSCA first)" : string.Empty)
            + (content.SkippedOtherCountries > 0 ? $", {content.SkippedOtherCountries} certificate(s) of other countries skipped" : string.Empty)
            + (content.SkippedNotCa > 0 ? $", {content.SkippedNotCa} non-CA certificate(s) skipped" : string.Empty)
            + ". The home services pick them up within a minute.";
    }

    private static string? ImageType(byte[] data) =>
        data is [0xFF, 0xD8, 0xFF, ..] ? "image/jpeg"
        : data is [0x89, 0x50, 0x4E, 0x47, ..] ? "image/png"
        : null;

    /// <summary>The register's alpha-2 country, for the C= attribute of its certificates.</summary>
    public static string Alpha2(string alpha3) => alpha3.ToUpperInvariant() switch
    {
        "JOR" => "JO",
        _ => throw new InvalidOperationException($"no civil register mapping for {alpha3}"),
    };

    private static async Task<string> RegisterPageAsync(CivilRegisterOptions options, ICivilRegisterStore store, IReadOnlyList<RegisterCheck> checks, string? seedStatus, Guid? prefill, string path, string? message, bool failed, CancellationToken ct)
    {
        static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
        var people = await store.PeopleAsync(ct);
        var certificates = await store.CertificatesAsync(ct);
        var crls = (await store.CrlsAsync(ct)).ToDictionary(c => c.CscaThumbprint, StringComparer.Ordinal);
        var body = new StringBuilder();
        body.Append(CultureInfo.InvariantCulture, $"""
            <div class="banner">This page may hold REAL personal data and real PKD material that you add on your own stack. It stays in this simulator's database ({(string.IsNullOrEmpty(options.ConnectionString) ? "in memory, lost on restart" : "PostgreSQL")}), is never committed and is not sent anywhere except to this stack's own home services as CSCA trust material. Do not use it on a shared or hosted demo.</div>
            <p>Simulated civil register and passport PKD of {E(options.Country)} (ADR-050). With checking on, the KYC simulator passes a {E(options.Country)} passport only when its number, names and date of birth match a person here; the face match is still simulated (capture reference triggers), the photo is the reference image a real civil ID provider would compare against.</p>
            """);
        if (!string.IsNullOrEmpty(message))
        {
            body.Append(CultureInfo.InvariantCulture, $"<div class=\"result {(failed ? "bad" : "ok")}\" role=\"{(failed ? "alert" : "status")}\">{E(message)}</div>");
        }

        // The last identity checks and, for a refused one, what differs; the row fills the form below.
        body.Append(CultureInfo.InvariantCulture, $"<h2 id=\"checks\">Last identity checks ({checks.Count})</h2>");
        if (checks.Count == 0)
        {
            body.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">None since the simulator started. When a traveller verifies a {E(options.Country)} passport, this list says whether it matched this register and, if not, which field differs.</p>");
        }
        else
        {
            body.Append("<table><tr><th>When (UTC)</th><th>Passport</th><th>Name in the profile</th><th>Result</th><th>Why</th><th></th></tr>");
            foreach (var c in checks)
            {
                var known = people.Any(p => p.PassportNumber == CivilRegisterCheck.DocumentNumber(c.Request.DocumentNumber));
                var add = c.Passed || known ? string.Empty : $"<a href=\"{path}?check={c.Id}#add\">Add this person</a>";
                body.Append(CultureInfo.InvariantCulture, $"<tr><td>{c.At.UtcDateTime:yyyy-MM-dd HH:mm:ss}</td><td>{E(c.Request.DocumentNumber)}</td><td>{E(c.Request.Surname)}, {E(c.Request.GivenNames)}</td><td>{(c.Passed ? "Passed" : "<strong>Failed</strong>")}</td><td>{E(c.Detail)}</td><td>{add}</td></tr>");
            }

            body.Append("</table>");
        }

        var from = checks.FirstOrDefault(c => c.Id == prefill)?.Request;
        body.Append(CultureInfo.InvariantCulture, $"<h2>People ({people.Count})</h2><table><tr><th>Photo</th><th>Name</th><th>Date of birth</th><th>Sex</th><th>National number</th><th>Passport</th><th>Expires</th><th></th></tr>");
        foreach (var p in people)
        {
            var photo = p.HasPhoto ? $"<img src=\"{path}/people/{p.Id}/photo\" alt=\"\" style=\"height:64px\">" : "<span class=\"note\">none</span>";
            body.Append(CultureInfo.InvariantCulture, $"<tr><td>{photo}</td><td>{E(p.Surname)}, {E(p.GivenNames)}{(p.Synthetic ? " <span class=\"note\">(synthetic demo)</span>" : string.Empty)}</td><td>{p.DateOfBirth:yyyy-MM-dd}</td><td>{E(p.Sex)}</td><td>{E(p.NationalNumber)}</td><td>{E(p.PassportNumber)}</td><td>{p.PassportExpiry:yyyy-MM-dd}</td><td><form method=\"post\" action=\"{path}/people/{p.Id}/delete\"><button class=\"secondary\">Remove</button></form></td></tr>");
        }

        body.Append(CultureInfo.InvariantCulture, $"""
            </table>
            <p class="note"><a href="{path}/seed-file">Save the people added by hand as a seed file</a> and put it at Platform/Cloud/local/civil-register.json on this computer: they come back after every reset. Git ignores that file; do not share it. {E(seedStatus)}</p>
            <h2 id="add">Add a person</h2>
            <p class="note">Type the names exactly as in the passport and in the traveller's profile. All given names must be there. Capital letters, spaces, hyphens and apostrophes make no difference.</p>
            <form method="post" action="{path}/people" enctype="multipart/form-data">
              <label>Given names <input name="givenNames" required maxlength="100" value="{E(from?.GivenNames)}"></label>
              <label>Surname <input name="surname" required maxlength="100" value="{E(from?.Surname)}"></label>
              <label>Date of birth <input name="dateOfBirth" type="date" required value="{from?.DateOfBirth:yyyy-MM-dd}"></label>
              <label>Sex <select name="sex"><option>M</option><option>F</option><option>X</option></select></label>
              <label>National number <input name="nationalNumber" required maxlength="20"></label>
              <label>Passport number <input name="passportNumber" required maxlength="20" value="{E(from?.DocumentNumber)}"></label>
              <label>Passport expiry <input name="passportExpiry" type="date" required></label>
              <label>Personal photo (JPEG or PNG, up to 2 MB) <input name="photo" type="file" accept="image/jpeg,image/png"></label>
              <button>Add to the register</button>
            </form>
            <h2>PKD: CSCA certificates ({certificates.Count})</h2>
            <p class="note">Uploaded CSCA certificates are imported into every home service's trust store within a minute and used for Passive Authentication of chips read by the traveller app. Without a current CRL, Passive Authentication is inconclusive (revocation cannot be checked), so upload the CSCA's CRL as well.</p>
            <table><tr><th>Subject</th><th>Valid</th><th>SHA-256</th><th>CRL</th><th>Source</th><th></th></tr>
            """);
        foreach (var c in certificates)
        {
            var crl = crls.TryGetValue(c.Thumbprint, out var held) ? $"this update {held.ThisUpdate:yyyy-MM-dd}, next {held.NextUpdate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "none"}" : "<span class=\"note\">none</span>";
            body.Append(CultureInfo.InvariantCulture, $"<tr><td>{E(c.Subject)}</td><td>{c.NotBefore:yyyy-MM-dd} to {c.NotAfter:yyyy-MM-dd}</td><td><code>{E(c.Thumbprint[..16])}</code></td><td>{crl}</td><td>{E(c.Source)}</td><td><form method=\"post\" action=\"{path}/pkd/{c.Thumbprint}/delete\"><button class=\"secondary\">Remove</button></form></td></tr>");
        }

        body.Append(CultureInfo.InvariantCulture, $"""
            </table>
            <h2>Upload PKD material</h2>
            <form method="post" action="{path}/pkd" enctype="multipart/form-data">
              <label>CSCA certificate (.cer, .crt, .pem, .der), CRL (.crl), CSCA Master List (.ml) or PKD download (.ldif), up to 20 MB <input name="file" type="file" required></label>
              <button>Upload</button>
            </form>
            <p class="note">Only {E(options.Country)} CA certificates are kept; other countries' certificates in a master list or LDIF file are skipped.</p>
            """);
        return Html.Page($"{options.Country} civil register and PKD (simulated)", body.ToString());
    }
}
