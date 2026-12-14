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
    private NodeHost _sa = null!;
    private NodeHost _ae = null!;
    private string _saConnection = string.Empty;

    public async ValueTask InitializeAsync()
    {
        _saConnection = await db.CreateNodeDatabaseAsync("SA");
        _sa = new NodeHost("SA", _saConnection);
        _ae = new NodeHost("AE", await db.CreateNodeDatabaseAsync("AE"));
    }

    public async ValueTask DisposeAsync()
    {
        await _sa.DisposeAsync();
        await _ae.DisposeAsync();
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
        var response = await _sa.CreateClient().SendAsync(Get("/api/countries/SA/audit/head", _sa.IssueToken("sa-officer", "SA", Permissions.AuditRead)), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ae_officer_token_on_sa_node_is_denied_and_audited()
    {
        var aeToken = _ae.IssueToken("ae-officer", "AE", Permissions.AuditRead);
        var response = await _sa.CreateClient().SendAsync(Get("/api/countries/SA/audit/head", aeToken), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(await AuditActionsAsync(), a => a == "authentication.rejected|denied");
    }

    [Fact]
    public async Task Ae_token_claiming_sa_country_is_still_denied()
    {
        // The AE node signs a token that claims SA: the SA node does not trust AE keys at all.
        var forged = _ae.IssueToken("ae-officer", "SA", Permissions.AuditRead);
        var response = await _sa.CreateClient().SendAsync(Get("/api/countries/SA/audit/head", forged), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Own_issuer_token_with_another_country_claim_is_denied_and_audited()
    {
        var misissued = _sa.IssueToken("sa-officer", "AE", Permissions.AuditRead);
        var response = await _sa.CreateClient().SendAsync(Get("/api/countries/SA/audit/head", misissued), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(await AuditActionsAsync(), a => a == "country.mismatch|denied");
    }

    [Fact]
    public async Task Route_naming_another_country_is_denied_and_audited()
    {
        var response = await _sa.CreateClient().SendAsync(Get("/api/countries/AE/audit/head", _sa.IssueToken("sa-officer", "SA", Permissions.AuditRead)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(await AuditActionsAsync(), a => a == "country.route-mismatch|denied");
    }

    [Fact]
    public async Task Query_parameters_and_headers_cannot_change_the_country()
    {
        var request = Get("/api/countries/SA/audit/head?countryCode=AE&country=AE", _sa.IssueToken("sa-officer", "SA", Permissions.AuditRead));
        request.Headers.Add("X-Country-Code", "AE");
        request.Headers.Add("X-Port-Id", "AE");
        var response = await _sa.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        // The request stays bound to SA: it reads the SA node's own chain head, never AE data.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var head = await response.Content.ReadFromJsonAsync<AuditChainHeadView>(TestContext.Current.CancellationToken);
        Assert.NotNull(head);
        var saOwnHead = await ReadHeadAsync(_saConnection);
        Assert.Equal(saOwnHead, head.LastHash);
    }

    [Fact]
    public async Task Missing_permission_is_denied_and_audited()
    {
        var response = await _sa.CreateClient().SendAsync(Get("/api/countries/SA/audit/head", _sa.IssueToken("sa-clerk", "SA")), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(await AuditActionsAsync(), a => a == "permission.denied|denied");
    }

    [Fact]
    public async Task Anonymous_request_is_unauthorised()
    {
        var response = await _sa.CreateClient().SendAsync(Get("/api/countries/SA/audit/head", null), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Each_node_publishes_only_its_own_keys()
    {
        var saKeys = await _sa.CreateClient().GetStringAsync("/.well-known/jwks.json", TestContext.Current.CancellationToken);
        var aeKeys = await _ae.CreateClient().GetStringAsync("/.well-known/jwks.json", TestContext.Current.CancellationToken);
        Assert.NotEqual(saKeys, aeKeys);
        Assert.DoesNotContain("\"d\"", saKeys, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Denials_keep_the_audit_chain_intact()
    {
        await _sa.CreateClient().SendAsync(Get("/api/countries/AE/audit/head", _sa.IssueToken("sa-officer", "SA", Permissions.AuditRead)), TestContext.Current.CancellationToken);
        await _sa.CreateClient().SendAsync(Get("/api/countries/SA/audit/head", _ae.IssueToken("ae-officer", "AE")), TestContext.Current.CancellationToken);

        var result = await _sa.AuditVerifier.VerifyAsync(TestContext.Current.CancellationToken);
        Assert.True(result.IsIntact, result.Problem);
        Assert.True(result.EventsChecked >= 2);
    }

    private async Task<List<string>> AuditActionsAsync()
    {
        await using var connection = new NpgsqlConnection(_saConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT action || '|' || outcome FROM audit_event WHERE country_code = 'SA' ORDER BY sequence", connection);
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
