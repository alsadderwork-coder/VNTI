using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Authorisations;

public sealed record CarrierPolicyInput(decimal AvailabilityTargetPercent, string Fallback, string Instructions, string Contact);

public sealed record CarrierPolicyView(int Version, decimal AvailabilityTargetPercent, string Fallback, string Instructions, string Contact, string CreatedBy, DateTimeOffset CreatedAt);

public sealed record CarrierPolicySettings(IReadOnlyList<string> Fallbacks, decimal MinimumAvailabilityPercent, CarrierPolicyView? Current);

/// <summary>
/// The destination's carrier check availability target and fallback (FR-CRE-012). Each save is a new
/// version, published to the home, which serves it publicly so carriers can read it while this node is down.
/// </summary>
public sealed class SvcCarrierPolicy(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, IMemberDirectory directory, TimeProvider timeProvider)
{
    public async Task<CarrierPolicySettings> GetAsync(CancellationToken cancellationToken)
    {
        var current = await CurrentAsync(cancellationToken);
        return new CarrierPolicySettings(CarrierPolicyRules.Fallbacks, CarrierPolicyRules.MinimumAvailabilityPercent, current is null ? null : View(current));
    }

    public async Task<CarrierPolicyView> SaveAsync(CarrierPolicyInput input, string actor, CancellationToken cancellationToken)
    {
        var instructions = input.Instructions.Trim();
        var contact = (input.Contact ?? string.Empty).Trim();
        CarrierPolicyRules.Validate(input.AvailabilityTargetPercent, input.Fallback, instructions, contact);
        var session = unitOfWork.Session;
        var latest = await session.Query<CarrierPolicy>().MaxAsync(p => (int?)p.PolicyVersion, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var policy = CarrierPolicy.Create(Guid.CreateVersion7(), node.CountryValue, (latest ?? 0) + 1, input.AvailabilityTargetPercent, input.Fallback, instructions, contact, actor, now);
        await session.SaveAsync(policy, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "carrier-policy.saved", AuditOutcomes.Succeeded, TargetType: nameof(CarrierPolicy), TargetId: policy.Id.ToString(), Reason: $"v{policy.PolicyVersion} {policy.Fallback} {policy.AvailabilityTargetPercent}%"), cancellationToken);
        await PublishAsync(policy, cancellationToken);
        return View(policy);
    }

    /// <summary>Publishes the current policy again, for example after a home service was restored or a member joined.</summary>
    public async Task<bool> RepublishAsync(CancellationToken cancellationToken)
    {
        var current = await CurrentAsync(cancellationToken);
        if (current is not null)
        {
            await PublishAsync(current, cancellationToken);
        }

        return current is not null;
    }

    /// <summary>Publishes the policy to every member's traveller home service listed in the directory (ADR-031).</summary>
    private async Task PublishAsync(CarrierPolicy policy, CancellationToken cancellationToken)
    {
        var publication = new CarrierPolicyV1(node.CountryValue, policy.PolicyVersion, policy.AvailabilityTargetPercent, policy.Fallback, policy.Instructions, policy.Contact, policy.CreatedAt);
        foreach (var home in directory.HomeServices())
        {
            await unitOfWork.Session.EnqueueAsync(home, MessageTypes.CarrierPolicyPublished, MessagePurposes.CataloguePublication, policy.Id.ToString(), publication, timeProvider.GetUtcNow(), cancellationToken);
        }
    }

    private async Task<CarrierPolicy?> CurrentAsync(CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<CarrierPolicy>().OrderByDescending(p => p.PolicyVersion).FirstOrDefaultAsync(cancellationToken);

    private static CarrierPolicyView View(CarrierPolicy p) =>
        new(p.PolicyVersion, p.AvailabilityTargetPercent, p.Fallback, p.Instructions, p.Contact, p.CreatedBy, p.CreatedAt);
}
