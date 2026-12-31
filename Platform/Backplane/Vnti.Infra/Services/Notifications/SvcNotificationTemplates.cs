using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Notifications;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Notifications;

public sealed record NotificationTemplateView(Guid Id, string EventKey, string Language, string Channel, int TemplateVersion, string Subject, string Body, string CreatedBy, DateTimeOffset CreatedAt);

public sealed record NotificationTemplateInput(string EventKey, string Language, string Channel, string Subject, string Body);

public sealed record NotificationTemplateCatalogue(IReadOnlyList<string> Events, IReadOnlyList<string> Languages, IReadOnlyList<string> Channels, IReadOnlyList<string> Placeholders, IReadOnlyList<NotificationTemplateView> Current);

/// <summary>
/// This destination's traveller notification templates (FR-NOT-002, FR-ADM-001). The node fills
/// them in when a status changes and sends the text to the home; a status without a template of its
/// own uses the "default" template, and without any template the home's built-in text is used.
/// </summary>
public sealed class SvcNotificationTemplates(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, TimeProvider timeProvider)
{
    public async Task<NotificationTemplateCatalogue> CatalogueAsync(CancellationToken cancellationToken)
    {
        var current = (await CurrentAsync(cancellationToken)).Select(View).ToList();
        return new NotificationTemplateCatalogue(NotificationTemplateRules.Events, NotificationTemplateRules.Languages, NotificationTemplateRules.Channels, NotificationTemplateRules.Placeholders, current);
    }

    public async Task<IReadOnlyList<NotificationTemplateView>> HistoryAsync(string eventKey, string language, string channel, CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<NotificationTemplate>()
            .Where(t => t.EventKey == eventKey && t.Language == language && t.Channel == channel)
            .OrderByDescending(t => t.TemplateVersion)
            .ToListAsync(cancellationToken))
        .Select(View)
        .ToList();

    public async Task<NotificationTemplateView> SaveAsync(NotificationTemplateInput input, string actor, CancellationToken cancellationToken)
    {
        var eventKey = input.EventKey.Trim();
        var language = input.Language.Trim();
        var channel = input.Channel.Trim();
        var subject = input.Subject.Trim();
        var body = input.Body.Trim();
        NotificationTemplateRules.Validate(eventKey, language, channel, subject, body);

        var session = unitOfWork.Session;
        var latest = await session.Query<NotificationTemplate>()
            .Where(t => t.EventKey == eventKey && t.Language == language && t.Channel == channel)
            .MaxAsync(t => (int?)t.TemplateVersion, cancellationToken);
        var template = NotificationTemplate.Create(Guid.CreateVersion7(), node.CountryValue, eventKey, language, channel, (latest ?? 0) + 1, subject, body, actor, timeProvider.GetUtcNow());
        await session.SaveAsync(template, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "notification-template.saved", AuditOutcomes.Succeeded, TargetType: nameof(NotificationTemplate), TargetId: template.Id.ToString(), Reason: $"{eventKey}/{language}/{channel} v{template.TemplateVersion}"), cancellationToken);
        return View(template);
    }

    /// <summary>The newest template per language and channel for this status, else the default event's.</summary>
    public async Task<IReadOnlyList<RenderedNotice>> RenderAsync(string status, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken)
    {
        var current = await CurrentAsync(cancellationToken);
        return current
            .Where(t => t.EventKey == status || (t.EventKey == NotificationTemplateRules.DefaultEvent && !NotificationTemplateRules.OwnText.Contains(status)))
            .GroupBy(t => (t.Language, t.Channel))
            .Select(g => g.OrderBy(t => t.EventKey == status ? 0 : 1).First())
            .Select(t => new RenderedNotice(t.Language, t.Channel, NotificationTemplateRules.Render(t.Subject, values), NotificationTemplateRules.Render(t.Body, values), t.TemplateVersion))
            .OrderBy(n => n.Language, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<IReadOnlyList<NotificationTemplate>> CurrentAsync(CancellationToken cancellationToken)
    {
        var all = await unitOfWork.Session.Query<NotificationTemplate>().ToListAsync(cancellationToken);
        return all.GroupBy(t => (t.EventKey, t.Language, t.Channel))
            .Select(g => g.MaxBy(t => t.TemplateVersion)!)
            .OrderBy(t => t.EventKey, StringComparer.Ordinal).ThenBy(t => t.Language, StringComparer.Ordinal)
            .ToList();
    }

    private static NotificationTemplateView View(NotificationTemplate t) =>
        new(t.Id, t.EventKey, t.Language, t.Channel, t.TemplateVersion, t.Subject, t.Body, t.CreatedBy, t.CreatedAt);
}
