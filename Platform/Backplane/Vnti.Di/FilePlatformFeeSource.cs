using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Vnti.Core.Services.Payments;
using Vnti.Contracts.Federation;

namespace Vnti.Di;

/// <summary>
/// The operator's platform fee for this node's country (ADR-032 A4): a file holding a document signed by the operator
/// root (typ vnti-platform-fee+jwt), verified against the operator root this node pinned. Re-read when the file
/// changes. A missing, unverifiable or other-country schedule means no platform fee, and is logged.
/// </summary>
public sealed partial class FilePlatformFeeSource(string path, string country, TrustRegistry registry, TimeProvider timeProvider, ILogger<FilePlatformFeeSource> logger) : IPlatformFeeSource, IDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _hash;
    private PlatformFee? _current;

    public async Task<PlatformFee?> CurrentAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            string document;
            try
            {
                document = (await File.ReadAllTextAsync(path, cancellationToken)).Trim();
            }
            catch (IOException e)
            {
                LogUnusable(logger, path, e.Message);
                return _current = null;
            }

            var hash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(document)));
            if (hash == _hash && _current is not null)
            {
                return _current;
            }

            var (payload, problem) = await SignedDocument.VerifyAsync(document, FederationProtocol.PlatformFeeType, FederationProtocol.OperatorAuthority, registry.RootKeys(FederationProtocol.OperatorAuthority), timeProvider);
            var fee = payload?.Deserialize<PlatformFee>(Json);
            problem ??= fee is null ? "empty schedule" : fee.Validate() is { Count: > 0 } invalid ? string.Join("; ", invalid) : null;
            problem ??= !string.Equals(fee!.Country, country, StringComparison.OrdinalIgnoreCase) ? $"schedule is for {fee.Country}, this node is {country}" : null;
            if (problem is not null)
            {
                LogUnusable(logger, path, problem);
                _hash = hash;
                return _current = null;
            }

            _hash = hash;
            return _current = fee;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Platform fee schedule {Path} not applied: {Reason}. No platform fee is charged.")]
    private static partial void LogUnusable(ILogger logger, string path, string reason);
}
