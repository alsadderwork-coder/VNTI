using System.Net;
using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;
using Vnti.Core.Domain.Common;

namespace Vnti.Infra.Storage;

/// <summary>
/// ADR-058: the country's object storage (RustFS, or any S3-compatible store). Off by default; with it off every
/// document stays encrypted in its own database row, as before.
/// </summary>
public sealed class ObjectStorageOptions
{
    public const string Section = "ObjectStorage";

    public bool Enabled { get; set; }

    /// <summary>The S3 endpoint, for example <c>http://rustfs:9000</c>; path-style addressing is always used.</summary>
    public string? ServiceUrl { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    public string Region { get; set; } = "us-east-1";

    /// <summary>One bucket per deployment, for example <c>vnti-home-jm</c> or <c>vnti-node-jm</c>.</summary>
    public string? Bucket { get; set; }

    /// <summary>Create the bucket when it does not exist (development and demo); production creates it out of band.</summary>
    public bool CreateBucket { get; set; } = true;
}

/// <summary>Raw object operations; the content is always encrypted before it gets here.</summary>
public interface IObjectStore
{
    Task PutAsync(string key, byte[] content, CancellationToken cancellationToken);

    /// <summary>Null when the object does not exist.</summary>
    Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken);

    Task CopyAsync(string sourceKey, string targetKey, CancellationToken cancellationToken);

    /// <summary>Removing a missing object is not an error.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

/// <summary>An S3-compatible bucket, configured the way AMAN talks to RustFS (path style, plain http allowed for in-cluster addresses).</summary>
public sealed class S3ObjectStore : IObjectStore, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly string _bucket;
    private readonly bool _createBucket;
    private readonly SemaphoreSlim _bucketGate = new(1, 1);
    private volatile bool _bucketReady;

    public S3ObjectStore(ObjectStorageOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ServiceUrl, "ObjectStorage:ServiceUrl");
        ArgumentException.ThrowIfNullOrWhiteSpace(options.AccessKey, "ObjectStorage:AccessKey");
        ArgumentException.ThrowIfNullOrWhiteSpace(options.SecretKey, "ObjectStorage:SecretKey");
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Bucket, "ObjectStorage:Bucket");
        _bucket = options.Bucket;
        _createBucket = options.CreateBucket;
        _client = new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey), new AmazonS3Config
        {
            ServiceURL = options.ServiceUrl,
            ForcePathStyle = true,
            UseHttp = options.ServiceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
            AuthenticationRegion = options.Region,
        });
    }

    public async Task PutAsync(string key, byte[] content, CancellationToken cancellationToken)
    {
        await EnsureBucketAsync(cancellationToken);
        using var stream = new MemoryStream(content, writable: false);
        await _client.PutObjectAsync(new PutObjectRequest { BucketName = _bucket, Key = key, InputStream = stream, ContentType = "application/octet-stream" }, cancellationToken);
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _client.GetObjectAsync(_bucket, key, cancellationToken);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            return buffer.ToArray();
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task CopyAsync(string sourceKey, string targetKey, CancellationToken cancellationToken)
    {
        await EnsureBucketAsync(cancellationToken);
        await _client.CopyObjectAsync(new CopyObjectRequest { SourceBucket = _bucket, SourceKey = sourceKey, DestinationBucket = _bucket, DestinationKey = targetKey }, cancellationToken);
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await _client.DeleteObjectAsync(_bucket, key, cancellationToken);
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _bucketGate.Dispose();
    }

    private async Task EnsureBucketAsync(CancellationToken cancellationToken)
    {
        if (_bucketReady || !_createBucket)
        {
            return;
        }

        await _bucketGate.WaitAsync(cancellationToken);
        try
        {
            if (!_bucketReady && !await AmazonS3Util.DoesS3BucketExistV2Async(_client, _bucket, cancellationToken))
            {
                try
                {
                    await _client.PutBucketAsync(new PutBucketRequest { BucketName = _bucket, UseClientRegion = true }, cancellationToken);
                }
                catch (AmazonS3Exception e) when (e.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists")
                {
                }
            }

            _bucketReady = true;
        }
        finally
        {
            _bucketGate.Release();
        }
    }
}

/// <summary>
/// Where a document's encrypted content lives (ADR-058). Callers encrypt and decrypt as before, with their store's
/// field key; this only decides between the row and the bucket. Object keys are <c>{area}/{document id}</c>.
/// </summary>
public sealed class DocumentContent(IObjectStore? store)
{
    public const string TravellerAttachments = "traveller-attachments";
    public const string CaseAttachments = "case-attachments";
    public const string FinancialDocuments = "financial-documents";

    /// <summary>True when new content goes to object storage.</summary>
    public bool UsesObjectStorage => store is not null;

    public static bool Has(IStoredDocument document) => document.ContentProtected is not null || document.ContentKey is not null;

    /// <summary>Stores already encrypted content. With object storage the object is written before the row is saved.</summary>
    public async Task SetAsync(IStoredDocument document, string area, string protectedContent, CancellationToken cancellationToken)
    {
        if (store is null)
        {
            document.ContentProtected = protectedContent;
            document.ContentKey = null;
            return;
        }

        var key = KeyFor(area, document.Id);
        await store.PutAsync(key, Encoding.UTF8.GetBytes(protectedContent), cancellationToken);
        document.ContentKey = key;
        document.ContentProtected = null;
    }

    /// <summary>The encrypted content, or null when it was removed (also when its object is missing).</summary>
    public async Task<string?> GetAsync(IStoredDocument document, CancellationToken cancellationToken)
    {
        if (document.ContentProtected is not null)
        {
            return document.ContentProtected;
        }

        if (document.ContentKey is null)
        {
            return null;
        }

        var objectStore = store ?? throw new InvalidOperationException($"document {document.Id} is in object storage but ObjectStorage is not enabled");
        var bytes = await objectStore.GetAsync(document.ContentKey, cancellationToken);
        return bytes is null ? null : Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Gives <paramref name="target"/> its own copy, so either can be removed without touching the other.</summary>
    public async Task CopyAsync(IStoredDocument source, IStoredDocument target, string area, CancellationToken cancellationToken)
    {
        if (source.ContentKey is not null && store is not null)
        {
            var key = KeyFor(area, target.Id);
            await store.CopyAsync(source.ContentKey, key, cancellationToken);
            target.ContentKey = key;
            target.ContentProtected = null;
            return;
        }

        var content = await GetAsync(source, cancellationToken);
        if (content is not null)
        {
            await SetAsync(target, area, content, cancellationToken);
        }
    }

    /// <summary>Removes the content: the object is deleted at once, then the row's fields are cleared.</summary>
    public async Task RemoveAsync(IStoredDocument document, CancellationToken cancellationToken)
    {
        if (document.ContentKey is { } key)
        {
            var objectStore = store ?? throw new InvalidOperationException($"document {document.Id} is in object storage but ObjectStorage is not enabled");
            await objectStore.DeleteAsync(key, cancellationToken);
        }

        document.ContentKey = null;
        document.ContentProtected = null;
    }

    private static string KeyFor(string area, Guid id) => $"{area}/{id:N}";
}
