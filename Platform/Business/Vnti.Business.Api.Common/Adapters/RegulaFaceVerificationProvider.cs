using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.Api.Common.Adapters;

/// <summary>ADR-075: the country's own Regula Face SDK web service, at <c>Business:RegulaFace</c>.</summary>
/// <param name="MatchThreshold">The lowest similarity (0 to 1) that counts as the same person. The country sets it from its own accuracy tests.</param>
public sealed record RegulaFaceOptions(Uri? BaseUrl, decimal MatchThreshold)
{
    public const string Section = "RegulaFace";

    /// <summary>A starting value to be replaced after the country's own test (hand-over A405); it is not a certified setting.</summary>
    public const decimal DefaultMatchThreshold = 0.75m;

    public static RegulaFaceOptions From(IConfiguration business)
    {
        ArgumentNullException.ThrowIfNull(business);
        var section = business.GetSection(Section);
        var threshold = section.GetValue("MatchThreshold", DefaultMatchThreshold);
        if (threshold is <= 0m or > 1m)
        {
            throw new InvalidOperationException("Business:RegulaFace:MatchThreshold is a similarity above 0 and at most 1.");
        }

        var url = section["BaseUrl"];
        return new(string.IsNullOrWhiteSpace(url) ? null : new Uri(url.EndsWith('/') ? url : url + "/"), threshold);
    }
}

/// <summary>
/// ADR-075: identity verification with Regula Face SDK. The traveller app ran the liveness check with the SDK against
/// the country's Face API; this adapter asks that server, not the phone, for the outcome, and compares the live face
/// with the portrait from the passport chip that the home service verified. The outcomes leave this class and, since
/// ADR-076, the aligned crops of the two compared faces, for officers to look at. The session (selfie and video) is deleted at the provider once it is judged, which also makes a capture usable once.
/// API: Regula Face SDK web service 8 (GET and DELETE /api/v2/liveness, POST /api/match
/// with outputImageParams.crop, which adds a Base64 "crop" to every detected face:
/// https://github.com/regulaforensics/FaceSDK-web-openapi/blob/master/match.yml).
/// </summary>
public sealed class RegulaFaceVerificationProvider(HttpClient http, decimal matchThreshold, ILogger<RegulaFaceVerificationProvider> logger) : IIdentityVerificationProvider
{
    // Regula image source types: https://docs.regulaforensics.com/develop/face-sdk/web-service/development/enums/image-source/
    private const int DocumentPrinted = 1;
    private const int DocumentRfid = 2;
    private const int Live = 3;
    private const int Confirmed = 0;

    /// <summary>FR_FACE_NOT_DETECTED in the vendor's result codes.</summary>
    private const int NoFace = 2;

    // FaceImageQualityAlignType: a 3:4 portrait, the shape of a passport photo; 300 by 400 is the size the API documents for it.
    private const int AlignThreeByFour = 0;

    // Result codes: https://docs.regulaforensics.com/develop/face-sdk/web-service/development/enums/face-sdk-result-code/
    // The server itself cannot answer (internal error, configuration, no licence, not started): nothing about the traveller.
    private static readonly int[] ServiceFault = [7, 199, 200, 201];

    // The check did not finish: timeout, system error, cancelled, blocked or corrupted request, too poor images.
    private static readonly int[] Unfinished = [250, 251, 252, 256, 257, 260];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IdentityVerificationResult> VerifyAsync(string providerId, IdentityVerificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!FaceCaptureToken.TryParse(request.FaceToken, out var capture) || request.ReferencePortrait is not { Length: > 0 } portrait)
        {
            throw new ArgumentException("A real face capture and a passport portrait are required.", nameof(request));
        }

        try
        {
            var liveness = await LivenessAsync(capture, cancellationToken);
            var (match, photos) = liveness.Outcome == "Passed"
                ? await MatchAsync(capture, portrait, request.PrintedPortrait, cancellationToken)
                : (new ProviderEvidence("FaceMatch", "NotChecked", null, capture.TransactionId, BiometricModalities.Face, "not compared: the liveness check did not pass"), null);
            await DeleteAsync(capture, cancellationToken);
            return new IdentityVerificationResult(providerId, "NotSupported", [liveness, match], Photos: photos);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new ProviderUnavailableException(providerId, e);
        }
    }

    /// <summary>
    /// ADR-083: POST /api/detect with outputImageParams.crop adds a Base64 "crop" to every detected face
    /// (https://github.com/regulaforensics/FaceSDK-web-openapi/blob/master/detect.yml). A passport page often shows the
    /// photo twice, the second time small; the largest face is the photo.
    /// </summary>
    public async Task<byte[]?> PortraitAsync(string providerId, byte[] picture, CancellationToken cancellationToken)
    {
        try
        {
            var body = new { image = Convert.ToBase64String(picture), processParam = new { onlyCentralFace = false, outputImageParams = new { crop = new { type = AlignThreeByFour, size = new[] { 300, 400 } } } } };
            using var response = await http.PostAsJsonAsync("api/detect", body, Json, cancellationToken);
            response.EnsureSuccessStatusCode();
            var answer = await response.Content.ReadFromJsonAsync<DetectResponse>(Json, cancellationToken) ?? throw new JsonException("empty detection answer");
            ThrowOnServiceFault(answer.Code);
            if (answer.Code is not (0 or NoFace))
            {
                throw new JsonException($"the detection ended with code {answer.Code}");
            }

            // roi is [x, y, width, height].
            var face = answer.Results?.Detections?.Where(d => d.Crop is { Length: > 0 }).MaxBy(d => d.Roi is [_, _, var width, var height] ? width * height : 0);
            return face is null ? null : Convert.FromBase64String(face.Crop!);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or FormatException)
        {
            throw new ProviderUnavailableException(providerId, e);
        }
    }

    private async Task<ProviderEvidence> LivenessAsync(FaceCaptureToken capture, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"api/v2/liveness?transactionId={Uri.EscapeDataString(capture.TransactionId)}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return Liveness("Inconclusive", "the provider holds no such capture (already used, expired or never made)");
        }

        response.EnsureSuccessStatusCode();
        var info = await response.Content.ReadFromJsonAsync<LivenessTransaction>(Json, cancellationToken) ?? throw new JsonException("empty liveness answer");

        // The tag is what the home service issued to this traveller: another person's capture is not accepted.
        if (!string.Equals(info.Tag, capture.Tag, StringComparison.Ordinal))
        {
            return Liveness("Failed", "the capture was not made for this verification");
        }

        ThrowOnServiceFault(info.Code);
        return info switch
        {
            { Code: 0, Status: Confirmed } => Liveness("Passed", "Regula Face SDK liveness, decided by the country's Face API"),
            { Status: null } or { Code: null } => Liveness("Inconclusive", "the liveness check was not finished"),
            { Code: { } code } when Unfinished.Contains(code) => Liveness("Inconclusive", $"the provider gave no liveness decision (code {info.Code})"),
            _ => Liveness("Failed", $"liveness not confirmed (code {info.Code})"),
        };

        ProviderEvidence Liveness(string outcome, string method) => new("Liveness", outcome, null, capture.TransactionId, BiometricModalities.Face, method);
    }

    private async Task<(ProviderEvidence Match, IdentityPhotos? Photos)> MatchAsync(FaceCaptureToken capture, byte[] portrait, bool printed, CancellationToken cancellationToken)
    {
        var body = new
        {
            images = new object[]
            {
                new { index = 0, type = printed ? DocumentPrinted : DocumentRfid, data = Convert.ToBase64String(portrait) },
                new { index = 1, type = Live, livenessTransactionId = capture.TransactionId },
            },
            outputImageParams = new { crop = new { type = AlignThreeByFour, size = new[] { 300, 400 } } },
        };
        using var response = await http.PostAsJsonAsync("api/match", body, Json, cancellationToken);
        response.EnsureSuccessStatusCode();
        var answer = await response.Content.ReadFromJsonAsync<MatchResponse>(Json, cancellationToken) ?? throw new JsonException("empty match answer");
        ThrowOnServiceFault(answer.Code);
        var pair = answer.Results?.Where(r => (r.FirstIndex, r.SecondIndex) is (0, 1) or (1, 0)).ToList() ?? [];
        if (answer.Code != 0 || pair.Count == 0)
        {
            // For example no face found in the chip portrait or in the capture. Never a match, never a refusal.
            return (Match("Inconclusive", null, $"the provider could not compare the faces (code {answer.Code})"), null);
        }

        var similarity = pair.Max(r => r.Similarity) ?? throw new JsonException("no similarity in the match answer");
        if (similarity is < 0 or > 1 || double.IsNaN(similarity))
        {
            // The scale is a fraction. Anything else means the API changed: stop instead of guessing what 85 means.
            throw new JsonException("the similarity is not between 0 and 1");
        }

        var confidence = Math.Round((decimal)similarity, 4, MidpointRounding.ToZero);
        return (Match(confidence >= matchThreshold ? "Passed" : "Failed", confidence, FormattableString.Invariant($"live face compared with {(printed ? "the photo on the picture of the passport page" : "the chip portrait (DG2)")}, threshold {matchThreshold}")),
            new IdentityPhotos(Crop(0), Crop(1)));

        // A missing or unreadable crop leaves the photo out; the comparison stands.
        byte[]? Crop(int image)
        {
            var crop = answer.Detections?.FirstOrDefault(d => d.ImageIndex == image)?.Faces?.FirstOrDefault()?.Crop;
            var buffer = new byte[(crop?.Length ?? 0) * 3 / 4];
            return crop is { Length: > 0 } && Convert.TryFromBase64String(crop, buffer, out var length) ? buffer[..length] : null;
        }

        ProviderEvidence Match(string outcome, decimal? score, string method) => new("FaceMatch", outcome, score, capture.TransactionId, BiometricModalities.Face, method);
    }

    private static void ThrowOnServiceFault(int? code)
    {
        if (code is { } c && ServiceFault.Contains(c))
        {
            throw new HttpRequestException($"the Face API answered with service code {c}");
        }
    }

    /// <summary>The verdict stands even when the deletion fails; the storage's own expiry rule then removes the session.</summary>
    private async Task DeleteAsync(FaceCaptureToken capture, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.DeleteAsync($"api/v2/liveness?transactionId={Uri.EscapeDataString(capture.TransactionId)}", cancellationToken);
            if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            {
                logger.LogWarning("Face capture session {TransactionId} was not deleted at the provider: HTTP {Status}", capture.TransactionId, (int)response.StatusCode);
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(e, "Face capture session {TransactionId} was not deleted at the provider", capture.TransactionId);
        }
    }

    private sealed record LivenessTransaction(int? Code, int? Status, string? Tag);

    private sealed record MatchResponse(int Code, List<MatchResult>? Results, List<MatchDetection>? Detections = null);

    private sealed record DetectResponse(int Code, DetectResults? Results);

    private sealed record DetectResults(List<DetectedFace>? Detections);

    private sealed record DetectedFace(string? Crop, decimal[]? Roi);

    private sealed record MatchDetection(int ImageIndex, List<MatchFace>? Faces);

    private sealed record MatchFace(string? Crop);

    private sealed record MatchResult(int FirstIndex, int SecondIndex, double? Similarity);
}

/// <summary>
/// ADR-075: sends a verification of a real capture to Regula Face SDK and every other one to the country's adapter. A
/// real capture never falls back to the simulators: when the service is not configured it is unavailable.
/// </summary>
public sealed class FaceCaptureRouter(IIdentityVerificationProvider country, IIdentityVerificationProvider? regula) : IIdentityVerificationProvider
{
    public Task<IdentityVerificationResult> VerifyAsync(string providerId, IdentityVerificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (providerId != FaceCaptureToken.RegulaProvider && !FaceCaptureToken.IsCapture(request.FaceToken))
        {
            return country.VerifyAsync(providerId, request, cancellationToken);
        }

        return regula is null ? throw new ProviderUnavailableException(FaceCaptureToken.RegulaProvider) : regula.VerifyAsync(FaceCaptureToken.RegulaProvider, request, cancellationToken);
    }

    public Task<byte[]?> PortraitAsync(string providerId, byte[] picture, CancellationToken cancellationToken) =>
        providerId != FaceCaptureToken.RegulaProvider ? country.PortraitAsync(providerId, picture, cancellationToken)
        : regula is null ? throw new ProviderUnavailableException(FaceCaptureToken.RegulaProvider) : regula.PortraitAsync(FaceCaptureToken.RegulaProvider, picture, cancellationToken);

    /// <summary>Called after the country project registered its adapters, so every country gets it without a change of its own.</summary>
    public static void Register(CountryIntegrationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.Deployment != CountryDeployment.Home)
        {
            return;
        }

        var options = RegulaFaceOptions.From(builder.Settings);
        builder.DecorateHttpAdapter<IIdentityVerificationProvider>(AdapterIds.Kyc + "-regula-face", options.BaseUrl, (country, http, sp) =>
            new FaceCaptureRouter(country, http is null ? null : new RegulaFaceVerificationProvider(http, options.MatchThreshold, sp.GetRequiredService<ILogger<RegulaFaceVerificationProvider>>())));
    }
}
