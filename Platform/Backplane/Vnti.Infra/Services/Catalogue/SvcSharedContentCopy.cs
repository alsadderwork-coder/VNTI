using System.Security.Cryptography;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Operator;
using Vnti.Infra.NHibernate;

namespace Vnti.Infra.Services.Catalogue;

/// <summary>ADR-073: what a home service does with the operator's shared content (Home:SharedContent).</summary>
public sealed class HomeSharedContentOptions
{
    public const string Section = "Home:SharedContent";

    /// <summary>Sections this country does not show (hero, steps, questions, notices, potentialCountries).</summary>
    public List<string> HiddenSections { get; set; } = [];

    /// <summary>This country's own notice, shown before the shared ones.</summary>
    public SharedNotice? Notice { get; set; }
}

/// <summary>The operator's content service and its pinned public key, on a home service (Operator:BaseUrl, Operator:ContentKeyPath).</summary>
public sealed class OperatorContentSource(Uri? baseUrl, ECDsa? key)
{
    public Uri? BaseUrl { get; } = baseUrl;
    public ECDsa? Key { get; } = key;
    public bool Configured => BaseUrl is not null && Key is not null;
}

/// <summary>
/// ADR-073 decision 6: the home service keeps the latest operator content whose signature verifies against the pinned
/// key, and serves it to its traveller portal with this country's hidden sections removed and its own notice first.
/// </summary>
public sealed class SvcSharedContentCopy(UnitOfWork unitOfWork, OperatorContentSource source, HomeSharedContentOptions options, CatalogueCache cache, TimeProvider timeProvider)
{
    /// <summary>Stores a fetched bundle when it verifies and is newer; returns the stored version or null when refused.</summary>
    public async Task<int?> AcceptAsync(string bundle, CancellationToken cancellationToken)
    {
        if (source.Key is null || SharedContentSigning.Verify(bundle, source.Key) is not { } payload || payload.Content.Problems().Count > 0)
        {
            return null;
        }

        var session = unitOfWork.Session;
        var copy = await session.GetAsync<SharedContentCopy>(1, cancellationToken);
        if (copy is null)
        {
            copy = SharedContentCopy.Create();
            await session.SaveAsync(copy, cancellationToken);
        }
        else if (copy.VersionNumber >= payload.Version)
        {
            copy.FetchedAt = timeProvider.GetUtcNow();
            return copy.VersionNumber;
        }

        copy.VersionNumber = payload.Version;
        copy.BodyJson = payload.Content.ToJson();
        copy.SignedBundle = bundle;
        copy.PublishedAt = payload.PublishedAt;
        copy.FetchedAt = timeProvider.GetUtcNow();
        unitOfWork.AfterCommit(cache.InvalidateTermsAsync);
        return copy.VersionNumber;
    }

    /// <summary>The content for this country's traveller portal, or null when it has none (the portal shows its built-in text).</summary>
    public async Task<object?> ForPortalAsync(CancellationToken cancellationToken)
    {
        var copy = await unitOfWork.Session.GetAsync<SharedContentCopy>(1, cancellationToken);
        if (copy is null)
        {
            return options.Notice is null ? null : new { version = 0, content = SharedContent.Empty with { Notices = [options.Notice] } };
        }

        var content = SharedContent.Parse(copy.BodyJson).Without(options.HiddenSections);
        if (options.Notice is not null)
        {
            content = content with { Notices = [options.Notice, .. content.Notices ?? []] };
        }

        return new { version = copy.VersionNumber, publishedAt = copy.PublishedAt, content };
    }
}
