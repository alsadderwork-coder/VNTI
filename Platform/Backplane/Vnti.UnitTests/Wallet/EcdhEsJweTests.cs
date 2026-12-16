using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Vnti.Contracts.Credentials;

namespace Vnti.UnitTests.Wallet;

/// <summary>ECDH-ES direct key agreement JWE (RFC 7518 section 4.6) for OpenID4VP direct_post.jwt (ADR-027).</summary>
public sealed class EcdhEsJweTests
{
    // Interoperability fixture made with the Python jwcrypto library (synthetic key, generated for this test).
    private const string KeyJson = """{"crv": "P-256", "d": "sPFro-fekrBj83vwjMFN0if61tdBrEXabGc8jpcLcbg", "kid": "resp-1", "kty": "EC", "x": "QP8slUlB7fnFv_wu5YMEXratjstarx1JGA-ul8eRjWQ", "y": "NAui6BBPn5pVl_hsiGHMCvE93ArXTtFy-1JQ8X4PjQQ"}""";
    private const string A128 = "eyJhbGciOiJFQ0RILUVTIiwiYXB1IjoiUVd4cFkyVSIsImFwdiI6IlFtOWkiLCJlbmMiOiJBMTI4R0NNIiwiZXBrIjp7ImNydiI6IlAtMjU2Iiwia3R5IjoiRUMiLCJ4IjoiYlU1b0xjcUdyRllIdDk4ZnlfZ2xDTGJKM0t0VUVPM1hHdW5hXzN0M01UQSIsInkiOiI3UThUbVZLVDJ1Q04xYUZISml5ODFSbDZZeV9DSGV3Y0kzY3FnS2NqZXpnIn0sImtpZCI6InJlc3AtMSJ9..MgWQ-jhLrNN5B7hX._uYAqsHE-X02OrZ1LJgX1AN-_r_7s-QXvfntu9WoLXrsxhbbdB2XhPoJ.pZIZt45O0Ut0UoJw2ZmdHg";
    private const string A256 = "eyJhbGciOiJFQ0RILUVTIiwiYXB1IjoiUVd4cFkyVSIsImFwdiI6IlFtOWkiLCJlbmMiOiJBMjU2R0NNIiwiZXBrIjp7ImNydiI6IlAtMjU2Iiwia3R5IjoiRUMiLCJ4IjoiOWt6VzZoUDFDVWdsSGEzSU83NHplWGRTeVc1S29xT01Rc3M2X182MHIzNCIsInkiOiJxZ1d2cjFHcTlSMVZ0RVV1WGtKTklKZlFYMlZFVmJWeHVFQUlrdU00QVlnIn0sImtpZCI6InJlc3AtMSJ9..2jl1opVo2bWhG6Wm.f7yFgbudkpnpCHCxLcj7cCF36bugP3MPGwLa2uxrVZQrldRoxvSSpP1j.4dSYgn4LV_vae4yHGyb4XQ";

    [Theory]
    [InlineData(A128, "A128GCM")]
    [InlineData(A256, "A256GCM")]
    public void A_jwe_from_another_implementation_decrypts(string jwe, string enc)
    {
        using var key = ECDiffieHellman.Create(EcdhEsJwe.EcParameters(JsonNode.Parse(KeyJson)!.AsObject(), includePrivate: true));
        var decrypted = EcdhEsJwe.Decrypt(jwe, key, [EcdhEsJwe.A128Gcm, EcdhEsJwe.A256Gcm], "resp-1");
        Assert.Equal(enc, decrypted.Header["enc"]!.GetValue<string>());
        Assert.Equal("s-1", JsonNode.Parse(decrypted.Plaintext)!["state"]!.GetValue<string>());
    }

    [Fact]
    public void Round_trip_and_refusals()
    {
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var jwk = EcdhEsJwe.PublicJwk(key, "k-1");
        var jwe = EcdhEsJwe.Encrypt("""{"vp_token":{},"state":"x"}""", jwk, EcdhEsJwe.A256Gcm);
        Assert.Equal("""{"vp_token":{},"state":"x"}""", EcdhEsJwe.Decrypt(jwe, key, [EcdhEsJwe.A256Gcm], "k-1").Plaintext);

        Assert.Throws<CredentialException>(() => EcdhEsJwe.Decrypt(jwe, key, [EcdhEsJwe.A128Gcm], "k-1"));
        Assert.Throws<CredentialException>(() => EcdhEsJwe.Decrypt(jwe, key, [EcdhEsJwe.A256Gcm], "k-2"));
        using var other = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        Assert.Throws<CredentialException>(() => EcdhEsJwe.Decrypt(jwe, other, [EcdhEsJwe.A256Gcm]));
        var parts = jwe.Split('.');
        parts[3] = parts[3].Length > 2 ? (parts[3][0] == 'A' ? "B" : "A") + parts[3][1..] : parts[3];
        Assert.Throws<CredentialException>(() => EcdhEsJwe.Decrypt(string.Join('.', parts), key, [EcdhEsJwe.A256Gcm]));
    }
}
