using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Credentials;

namespace Vnti.UnitTests.Credentials;

public sealed class SdJwtVcTests
{
    private const string Issuer = "https://node.example";
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private readonly RsaSecurityKey _issuerKey = new(RSA.Create(3072)) { KeyId = "k1" };
    private readonly ECDsa _holder = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private string IssueCredential()
    {
        var visible = new JsonObject
        {
            ["iss"] = Issuer,
            ["iat"] = Now.ToUnixTimeSeconds(),
            ["nbf"] = Now.ToUnixTimeSeconds(),
            ["exp"] = Now.AddDays(90).ToUnixTimeSeconds(),
            ["vct"] = CredentialProtocol.AuthorisationVct,
            ["cnf"] = new JsonObject { ["jwk"] = EcJwk.PublicJwk(_holder) },
            ["status"] = new JsonObject { ["status_list"] = new JsonObject { ["idx"] = 3, ["uri"] = Issuer + "/statuslists/1" } },
            ["destination"] = "TT",
        };
        var selective = new Dictionary<string, JsonNode?>
        {
            ["authorisation_number"] = "TT-A-1",
            ["given_name"] = "Test",
            ["family_name"] = "Traveller",
            ["document_number"] = "X0000001",
        };
        return SdJwt.Issue(visible, selective, new SigningCredentials(_issuerKey, SecurityAlgorithms.RsaSha256), CredentialProtocol.SdJwtVcType);
    }

    private Task<VerifiedPresentation> Verify(string presentation, string audience = "verifier-1", string nonce = "n-1") =>
        CredentialVerifier.VerifyPresentationAsync(presentation, [_issuerKey], Issuer, CredentialProtocol.AuthorisationVct, audience, nonce, Now.AddMinutes(1));

    [Fact]
    public void Issued_credential_has_sd_jwt_vc_type_hides_selective_claims_and_ends_with_tilde()
    {
        var credential = IssueCredential();
        Assert.EndsWith("~", credential);
        var parts = SdJwtParts.Parse(credential);
        Assert.Equal(4, parts.Disclosures.Count);
        Assert.Null(parts.KeyBindingJwt);
        var token = new JsonWebToken(parts.IssuerJwt);
        Assert.Equal(CredentialProtocol.SdJwtVcType, token.Typ);
        Assert.DoesNotContain("X0000001", Base64UrlEncoder.Decode(token.EncodedPayload));
        Assert.Equal("sha-256", token.GetPayloadValue<string>("_sd_alg"));
    }

    [Fact]
    public async Task Presentation_reveals_only_the_chosen_claims()
    {
        var presentation = Holder.Present(IssueCredential(), ["authorisation_number"], _holder, "verifier-1", "n-1", Now.AddMinutes(1));
        var verified = await Verify(presentation);
        Assert.Equal(["authorisation_number"], verified.Disclosed.Keys);
        Assert.Equal("TT", verified.Visible["destination"]!.GetValue<string>());
        Assert.Equal(new StatusReference(Issuer + "/statuslists/1", 3), verified.Status);
    }

    [Fact]
    public async Task Wrong_nonce_audience_or_tampered_parts_are_rejected()
    {
        var credential = IssueCredential();
        var presentation = Holder.Present(credential, ["given_name"], _holder, "verifier-1", "n-1", Now.AddMinutes(1));
        await Assert.ThrowsAsync<CredentialException>(() => Verify(presentation, nonce: "other"));
        await Assert.ThrowsAsync<CredentialException>(() => Verify(presentation, audience: "verifier-2"));

        // A disclosure added after the KB-JWT was signed breaks sd_hash.
        var parts = SdJwtParts.Parse(presentation);
        var extra = SdJwtParts.Parse(credential).Disclosures.First(d => Disclosure.Parse(d).Name == "document_number");
        var smuggled = new SdJwtParts(parts.IssuerJwt, [.. parts.Disclosures, extra], null).WithoutKeyBinding + parts.KeyBindingJwt;
        var e = await Assert.ThrowsAsync<CredentialException>(() => Verify(smuggled));
        Assert.Contains("sd_hash", e.Message);

        // A forged disclosure has no digest in the credential.
        var forged = new SdJwtParts(parts.IssuerJwt, [Disclosure.Create("given_name", "Someone").Encoded], null);
        var forgedPresentation = forged.WithoutKeyBinding + Holder.Present(forged.WithoutKeyBinding, ["given_name"], _holder, "verifier-1", "n-1", Now.AddMinutes(1)).Split('~')[^1];
        await Assert.ThrowsAsync<CredentialException>(() => Verify(forgedPresentation));
    }

    [Fact]
    public async Task Presentation_signed_by_another_holder_key_is_rejected()
    {
        using var thief = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var presentation = Holder.Present(IssueCredential(), ["given_name"], thief, "verifier-1", "n-1", Now.AddMinutes(1));
        await Assert.ThrowsAsync<CredentialException>(() => Verify(presentation));
    }

    [Fact]
    public async Task Missing_key_binding_is_rejected()
    {
        await Assert.ThrowsAsync<CredentialException>(() => Verify(IssueCredential()));
    }

    [Fact]
    public async Task Key_proof_round_trips_and_checks_audience_and_type()
    {
        var proof = Holder.CreateProof(_holder, Issuer, "c-nonce", Now);
        var verified = await CredentialVerifier.VerifyProofAsync(proof, Issuer, Now.AddSeconds(30));
        Assert.Equal("c-nonce", verified.Nonce);
        Assert.Equal(EcJwk.Thumbprint(EcJwk.PublicJwk(_holder)), verified.Thumbprint);
        Assert.Equal(CredentialProtocol.ProofType, new JsonWebToken(proof).Typ);
        await Assert.ThrowsAsync<CredentialException>(() => CredentialVerifier.VerifyProofAsync(proof, "https://other.example", Now));
        await Assert.ThrowsAsync<CredentialException>(() => CredentialVerifier.VerifyProofAsync(proof, Issuer, Now.AddHours(1)));
    }

    [Fact]
    public void Jwk_with_private_key_is_refused()
    {
        var jwk = EcJwk.PublicJwk(_holder);
        jwk["d"] = "AAAA";
        Assert.Throws<CredentialException>(() => EcJwk.ReadPublic(jwk));
    }
}

public sealed class StatusListTests
{
    [Fact]
    public void Decodes_the_one_bit_example_from_the_draft()
    {
        // draft-ietf-oauth-status-list section 4.1: statuses 1,0,0,1,1,1,0,1, 1,1,0,0,0,1,0,1 with bits 1.
        var packed = StatusList.Decode("eNrbuRgAAhcBXQ");
        Assert.Equal([0xB9, 0xA3], packed);
        Assert.Equal(1, StatusList.Get(packed, 0, 1));
        Assert.Equal(0, StatusList.Get(packed, 1, 1));
        Assert.Equal(1, StatusList.Get(packed, 15, 1));
    }

    [Fact]
    public void Two_bit_lists_round_trip_least_significant_bits_first()
    {
        byte[] statuses = [0, 1, 2, 0, 2];
        var packed = StatusList.Decode(StatusList.Encode(statuses, 2));
        Assert.Equal(0b00_10_01_00, packed[0]);
        Assert.Equal(statuses, Enumerable.Range(0, 5).Select(i => StatusList.Get(packed, i, 2)));
        Assert.Throws<CredentialException>(() => StatusList.Get(packed, 8, 2));
    }

    [Fact]
    public async Task Token_verifies_and_reports_staleness_for_offline_use()
    {
        var key = new RsaSecurityKey(RSA.Create(3072));
        var now = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        const string uri = "https://node.example/statuslists/1";
        var token = StatusListToken.Create(uri, [0, 2, 1], 2, now, TimeSpan.FromHours(24), TimeSpan.FromMinutes(5), new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        Assert.Equal(CredentialProtocol.StatusListType, new JsonWebToken(token).Typ);

        var snapshot = await StatusListToken.ReadAsync(token, [key], uri);
        Assert.Equal(TokenStatus.Suspended, snapshot.StatusOf(1));
        Assert.Equal(TokenStatus.Invalid, snapshot.StatusOf(2));
        Assert.False(snapshot.ShouldRefresh(now.AddMinutes(1)));
        Assert.True(snapshot.ShouldRefresh(now.AddMinutes(6)));
        Assert.False(snapshot.IsExpired(now.AddHours(23)));
        Assert.True(snapshot.IsExpired(now.AddHours(24)));
        await Assert.ThrowsAsync<CredentialException>(() => StatusListToken.ReadAsync(token, [key], "https://node.example/statuslists/2"));
    }
}
