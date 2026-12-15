using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Security;

namespace Vnti.IntegrationTests.Isolation;

/// <summary>
/// M0b acceptance skeleton for AT-004 and AT-015 with a dummy resource (the node's audit chain head):
/// a token from another country's node is denied and audited, and no request input can move a
/// request into another country. Cache-key and topic tampering are covered when Redis and Kafka
/// arrive (M0b-2).
/// </summary>
public sealed class CountryBoundaryTests(PostgresFixture db) : IAsyncLifetime
{
    private NodeHost _jm = null!;
    private NodeHost _tt = null!;
    private string _jmConnection = string.Empty;

    public async ValueTask InitializeAsync()
    {
        _jmConnection = await db.CreateNodeDatabaseAsync("JM");
        _jm = new NodeHost("JM", _jmConnection);
        _tt = new NodeHost("TT", await db.CreateNodeDatabaseAsync("TT"));
    }

    public async ValueTask DisposeAsync()
    {
        await _jm.DisposeAsync();
        await _tt.DisposeAsync();
    }

    private static HttpRequestMessage Get(string path, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    [Fact]
    public async Task Own_officer_with_permission_reads_own_country()
    {
        var response = await _jm.CreateClient().SendAsync(Get("/api/countries/JM/audit/head", _jm.IssueToken("jm-officer", "JM", Permissions.AuditRead)), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ae_officer_token_on_jm_node_is_denied_and_audited()
    {
        var ttToken = _tt.IssueToken("tt-officer", "TT", Permissions.AuditRead);
        var response = await _jm.CreateClient().SendAsync(Get("/api/countries/JM/audit/head", ttToken), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(await AuditActionsAsync(), a => a == "authentication.rejected|denied");
    }

    [Fact]
    public async Task Ae_token_claiming_jm_country_is_still_denied()
    {
        // The TT node signs a token that claims JM: the JM node does not trust TT keys at all.
        var forged = _tt.IssueToken("tt-officer", "JM", Permissions.AuditRead);
        var response = await _jm.CreateClient().SendAsync(Get("/api/countries/JM/audit/head", forged), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Own_issuer_token_with_another_country_claim_is_denied_and_audited()
    {
        var misissued = _jm.IssueToken("jm-officer", "TT", Permissions.AuditRead);
        var response = await _jm.CreateClient().SendAsync(Get("/api/countries/JM/audit/head", misissued), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(await AuditActionsAsync(), a => a == "country.mismatch|denied");
    }

    [Fact]
    public async Task Route_naming_another_country_is_denied_and_audited()
    {
        var response = await _jm.CreateClient().SendAsync(Get("/api/countries/TT/audit/head", _jm.IssueToken("jm-officer", "JM", Permissions.AuditRead)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(await AuditActionsAsync(), a => a == "country.route-mismatch|denied");
    }

    [Fact]
    public async Task Query_parameters_and_headers_cannot_change_the_country()
    {
        var request = Get("/api/countries/JM/audit/head?countryCode=TT&country=TT", _jm.IssueToken("jm-officer", "JM", Permissions.AuditRead));
        request.Headers.Add("X-Country-Code", "TT");
        request.Headers.Add("X-Port-Id", "TT");
        var response = await _jm.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        // The request stays bound to JM: it reads the JM node's own chain head, never TT data.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var head = await response.Content.ReadFromJsonAsync<AuditChainHeadView>(TestContext.Current.CancellationToken);
        Assert.NotNull(head);
        var jmOwnHead = await ReadHeadAsync(_jmConnection);
        Assert.Equal(jmOwnHead, head.LastHash);
    }

    [Fact]
    public async Task Missing_permission_is_denied_and_audited()
    {
        var response = await _jm.CreateClient().SendAsync(Get("/api/countries/JM/audit/head", _jm.IssueToken("jm-clerk", "JM")), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(await AuditActionsAsync(), a => a == "permission.denied|denied");
    }

    [Fact]
    public async Task Anonymous_request_is_unauthorised()
    {
        var response = await _jm.CreateClient().SendAsync(Get("/api/countries/JM/audit/head", null), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Each_node_publishes_only_its_own_keys()
    {
        var jmKeys = await _jm.CreateClient().GetStringAsync("/.well-known/jwks.json", TestContext.Current.CancellationToken);
        var ttKeys = await _tt.CreateClient().GetStringAsync("/.well-known/jwks.json", TestContext.Current.CancellationToken);
        Assert.NotEqual(jmKeys, ttKeys);
        Assert.DoesNotContain("\"d\"", jmKeys, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Denials_keep_the_audit_chain_intact()
    {
        await _jm.CreateClient().SendAsync(Get("/api/countries/TT/audit/head", _jm.IssueToken("jm-officer", "JM", Permissions.AuditRead)), TestContext.Current.CancellationToken);
        await _jm.CreateClient().SendAsync(Get("/api/countries/JM/audit/head", _tt.IssueToken("tt-officer", "TT")), TestContext.Current.CancellationToken);

        var result = await _jm.AuditVerifier.VerifyAsync(TestContext.Current.CancellationToken);
        Assert.True(result.IsIntact, result.Problem);
        Assert.True(result.EventsChecked >= 2);
    }

    private async Task<List<string>> AuditActionsAsync()
    {
        await using var connection = new NpgsqlConnection(_jmConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT action || '|' || outcome FROM audit_event WHERE country_code = 'JM' ORDER BY sequence", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var actions = new List<string>();
        while (await reader.ReadAsync())
        {
            actions.Add(reader.GetString(0));
        }

        return actions;
    }

    private static async Task<string> ReadHeadAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT last_hash FROM audit_chain_head WHERE id = 1", connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }
}
