using System.Text.Json.Nodes;
using Vnti.Contracts.Credentials;

namespace Vnti.UnitTests.Credentials;

public sealed class Openid4VpTests
{
    private const string ResponseUri = "https://node.example/oid4vp/response";

    private static string Request(params string[] claims) => Openid4Vp.AuthorizationRequestUri(
        ResponseUri,
        "n-1",
        "s-1",
        Openid4Vp.DcqlQuery("authorisation", CredentialProtocol.AuthorisationVct, claims),
        Openid4Vp.ClientMetadata(["RS256"], ["ES256"]));

    [Fact]
    public void A_request_round_trips_with_the_redirect_uri_prefix()
    {
        var parsed = Openid4Vp.ParseAuthorizationRequest(Request("given_name", "family_name"));
        Assert.Equal("redirect_uri:" + ResponseUri, parsed.ClientId);
        Assert.Equal(ResponseUri, parsed.ResponseUri);
        Assert.Equal(("n-1", "s-1", "authorisation"), (parsed.Nonce, parsed.State, parsed.CredentialQueryId));
        Assert.Equal(CredentialProtocol.AuthorisationVct, parsed.Vct);
        Assert.Equal(["given_name", "family_name"], parsed.RequestedClaims);
    }

    [Fact]
    public void A_client_id_that_is_not_the_response_uri_is_refused()
    {
        var tampered = Request().Replace(Uri.EscapeDataString("redirect_uri:" + ResponseUri), Uri.EscapeDataString("redirect_uri:https://evil.example/cb"), StringComparison.Ordinal);
        Assert.Equal("invalid_client", Assert.Throws<CredentialException>(() => Openid4Vp.ParseAuthorizationRequest(tampered)).Code);
    }

    [Fact]
    public void The_dcql_query_asks_for_one_sd_jwt_vc_by_type()
    {
        var query = Openid4Vp.DcqlQuery("authorisation", CredentialProtocol.AuthorisationVct, ["authorisation_number"]);
        var credential = query["credentials"]![0]!;
        Assert.Equal("dc+sd-jwt", credential["format"]!.GetValue<string>());
        Assert.Equal(CredentialProtocol.AuthorisationVct, credential["meta"]!["vct_values"]![0]!.GetValue<string>());
        Assert.Equal("authorisation_number", credential["claims"]![0]!["path"]![0]!.GetValue<string>());
    }

    [Fact]
    public void The_vp_token_holds_one_presentation_per_query()
    {
        var token = Openid4Vp.VpToken("authorisation", "abc~");
        Assert.Equal("abc~", JsonNode.Parse(token)!["authorisation"]![0]!.GetValue<string>());
        Assert.Equal("abc~", Openid4Vp.ReadVpToken(token, "authorisation"));
        Assert.Throws<CredentialException>(() => Openid4Vp.ReadVpToken("{\"other\":[\"abc~\"]}", "authorisation"));
        Assert.Throws<CredentialException>(() => Openid4Vp.ReadVpToken("{\"authorisation\":[\"a~\",\"b~\"]}", "authorisation"));
        Assert.Throws<CredentialException>(() => Openid4Vp.ReadVpToken("not json", "authorisation"));
    }
}
