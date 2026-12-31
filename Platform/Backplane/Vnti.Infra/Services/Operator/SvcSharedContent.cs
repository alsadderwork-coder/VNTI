using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services;
using Vnti.Core.Services.Operator;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Operator;

public sealed record SharedContentVersionView(Guid Id, int VersionNumber, string Status, SharedContent Content, string? ChangeNote, string CreatedBy, DateTimeOffset CreatedAt,
    string? UpdatedBy, DateTimeOffset? UpdatedAt, string? PublishedBy, DateTimeOffset? PublishedAt, IReadOnlyList<string> Problems);

public sealed record SharedContentState(SharedContentVersionView? Published, SharedContentVersionView? Draft, IReadOnlyList<SharedContentVersionView> History);

/// <summary>
/// ADR-073 decision 6: the operator's shared traveller home page content. One draft at a time; publishing checks the
/// content, signs it with the operator content key and supersedes the previous published version. Home services fetch
/// the signed bundle (anonymous: the content is public and its signature is what they trust).
/// </summary>
public sealed class SvcSharedContent(UnitOfWork unitOfWork, SvcAudit audit, OperatorContentKey key, TimeProvider timeProvider)
{
    public async Task<SharedContentState> StateAsync(CancellationToken cancellationToken)
    {
        var all = await unitOfWork.Session.Query<SharedContentVersion>().OrderByDescending(v => v.VersionNumber).Take(30).ToListAsync(cancellationToken);
        return new SharedContentState(
            all.Where(v => v.Status == SharedContentStatuses.Published).Select(View).FirstOrDefault(),
            all.Where(v => v.Status == SharedContentStatuses.Draft).Select(View).FirstOrDefault(),
            all.Select(View).ToList());
    }

    /// <summary>Saves the draft, starting one from the published version when there is none.</summary>
    public async Task<SharedContentVersionView> SaveDraftAsync(SharedContent content, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var draft = await DraftAsync(actor, cancellationToken);
        draft.BodyJson = content.ToJson();
        draft.UpdatedBy = actor;
        draft.UpdatedAt = timeProvider.GetUtcNow();
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "operator.content-saved", AuditOutcomes.Succeeded, TargetType: "shared-content", TargetId: draft.VersionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)), cancellationToken);
        return View(draft);
    }

    public async Task<SharedContentVersionView> PublishAsync(string? changeNote, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var draft = await session.Query<SharedContentVersion>().SingleOrDefaultAsync(v => v.Status == SharedContentStatuses.Draft, cancellationToken)
            ?? throw ServiceProblemException.Conflict("no-draft", "there is no draft to publish");
        var content = SharedContent.Parse(draft.BodyJson);
        if (content.Problems() is { Count: > 0 } problems)
        {
            throw ServiceProblemException.Invalid("content", string.Join(" ", problems));
        }

        var now = timeProvider.GetUtcNow();
        var before = await session.Query<SharedContentVersion>().Where(v => v.Status == SharedContentStatuses.Published).Select(v => v.BodyJson).FirstOrDefaultAsync(cancellationToken);
        content = content.Numbered(before is null ? null : SharedContent.Parse(before), draft.VersionNumber);
        draft.BodyJson = content.ToJson();
        foreach (var published in await session.Query<SharedContentVersion>().Where(v => v.Status == SharedContentStatuses.Published).ToListAsync(cancellationToken))
        {
            published.Status = SharedContentStatuses.Superseded;
        }

        await session.FlushAsync(cancellationToken);
        draft.Status = SharedContentStatuses.Published;
        draft.ChangeNote = string.IsNullOrWhiteSpace(changeNote) ? null : changeNote.Trim()[..Math.Min(changeNote.Trim().Length, 500)];
        draft.PublishedBy = actor;
        draft.PublishedAt = now;
        draft.SignedBundle = SharedContentSigning.Sign(new SharedContentPayload(draft.VersionNumber, now, content), key.Key);
        await audit.AppendAsync(session, new AuditEntry(actor, "operator.content-published", AuditOutcomes.Succeeded, TargetType: "shared-content", TargetId: draft.VersionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)), cancellationToken);
        return View(draft);
    }

    public async Task DiscardDraftAsync(string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.Query<SharedContentVersion>().SingleOrDefaultAsync(v => v.Status == SharedContentStatuses.Draft, cancellationToken) is { } draft)
        {
            await session.DeleteAsync(draft, cancellationToken);
            await audit.AppendAsync(session, new AuditEntry(actor, "operator.content-discarded", AuditOutcomes.Succeeded, TargetType: "shared-content", TargetId: draft.VersionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)), cancellationToken);
        }
    }

    /// <summary>The signed bundle of the published version, or null before the first publication.</summary>
    public async Task<string?> PublishedBundleAsync(CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<SharedContentVersion>().Where(v => v.Status == SharedContentStatuses.Published).Select(v => v.SignedBundle).FirstOrDefaultAsync(cancellationToken);

    private async Task<SharedContentVersion> DraftAsync(string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.Query<SharedContentVersion>().SingleOrDefaultAsync(v => v.Status == SharedContentStatuses.Draft, cancellationToken) is { } draft)
        {
            return draft;
        }

        var latest = await session.Query<SharedContentVersion>().OrderByDescending(v => v.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        var published = await session.Query<SharedContentVersion>().SingleOrDefaultAsync(v => v.Status == SharedContentStatuses.Published, cancellationToken);
        draft = SharedContentVersion.Create(Guid.CreateVersion7(), (latest?.VersionNumber ?? 0) + 1, published?.BodyJson ?? SharedContent.Empty.ToJson(), actor, timeProvider.GetUtcNow());
        await session.SaveAsync(draft, cancellationToken);
        return draft;
    }

    private static SharedContentVersionView View(SharedContentVersion v)
    {
        var content = SharedContent.Parse(v.BodyJson);
        return new SharedContentVersionView(v.Id, v.VersionNumber, v.Status, content, v.ChangeNote, v.CreatedBy, v.CreatedAt, v.UpdatedBy, v.UpdatedAt, v.PublishedBy, v.PublishedAt,
            v.Status == SharedContentStatuses.Draft ? content.Problems() : []);
    }
}
