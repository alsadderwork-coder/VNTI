using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Security;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Identity;

public sealed record RoleView(string Code, string Name, string? NameAr, string? Description, IReadOnlyList<string> Permissions, bool BuiltIn, bool Active, int Holders, string? UpdatedBy, DateTimeOffset? UpdatedAt);

public sealed record RoleInput(string Name, string? NameAr, string? Description, IReadOnlyList<string> Permissions, bool Active = true);

public sealed record OverrideView(Guid Id, Guid AccountId, string Permission, bool Grant, DateTimeOffset StartsAt, DateTimeOffset? EndsAt, string Reason, string CreatedBy, DateTimeOffset CreatedAt, string? RevokedBy, DateTimeOffset? RevokedAt, bool ActiveNow);

public sealed record OverrideInput(string Permission, bool Grant, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, string Reason);

public sealed record AccessView(Guid AccountId, string Role, IReadOnlyList<string> RolePermissions, IReadOnlyList<string> Effective, IReadOnlyList<OverrideView> Overrides, AttributesView? Attributes = null);

/// <summary>ADR-055: attribute rules on a staff account. Null fields mean no rule.</summary>
public sealed record AttributesView(IReadOnlyList<string> ExtraRoles, IReadOnlyList<string> Networks, DateTimeOffset? AccessFrom, DateTimeOffset? AccessUntil, string? MaxGrantRisk, string? UpdatedBy, DateTimeOffset? UpdatedAt, bool Supported = true);

public sealed record AttributesInput(IReadOnlyList<string>? ExtraRoles, IReadOnlyList<string>? Networks, DateTimeOffset? AccessFrom, DateTimeOffset? AccessUntil, string? MaxGrantRisk, string Reason);

/// <summary>
/// Which permissions an account holds (ADR-039): its role's permissions from the role table (or the built-in
/// grants while a built-in role was never edited), plus active grants, minus active denials. Read at sign-in and
/// refresh, so a change applies from the person's next token.
/// </summary>
public static class AccessResolver
{
    public static bool Editable(ISession session) => session.SessionFactory.GetClassMetadata(typeof(StaffRole)) is not null;

    /// <summary>ADR-055: attribute rules exist in this store (the node).</summary>
    public static bool HasAttributes(ISession session) => session.SessionFactory.GetClassMetadata(typeof(AccountAccess)) is not null;

    public static async Task<AccountAccess?> AttributesAsync(ISession session, Guid accountId, CancellationToken cancellationToken) =>
        HasAttributes(session) ? await session.GetAsync<AccountAccess>(accountId, cancellationToken) : null;

    /// <summary>Why an account may not work now or from this address (ADR-055), or null. No rule row means no refusal.</summary>
    public static async Task<string?> AttributeRefusalAsync(ISession session, Guid accountId, System.Net.IPAddress? from, DateTimeOffset now, bool checkNetwork, CancellationToken cancellationToken) =>
        Refusal(await AttributesAsync(session, accountId, cancellationToken), from, now, checkNetwork);

    public static string? Refusal(AccountAccess? access, System.Net.IPAddress? from, DateTimeOffset now, bool checkNetwork = true)
    {
        if (access is null)
        {
            return null;
        }

        if (!access.InWindow(now))
        {
            return access.AccessUntil is { } until && until <= now ? $"access period ended {until:O}" : $"access period starts {access.AccessFrom:O}";
        }

        var networks = Parse(access.NetworksJson);
        return checkNetwork && networks.Count > 0 && !SvcIntegrationClients.Allowed(networks, from)
            ? $"address {(from is null ? "unknown" : SvcIntegrationClients.Normalise(from))} is not in the person's networks"
            : null;
    }

    public static async Task<IReadOnlyList<string>> RolePermissionsAsync(ISession session, string role, CancellationToken cancellationToken)
    {
        if (!Editable(session))
        {
            return Roles.PermissionsOf(role);
        }

        var stored = await session.Query<StaffRole>().Where(r => r.Code == role).Select(r => new { r.PermissionsJson, r.Active }).SingleOrDefaultAsync(cancellationToken);
        return stored is null ? Roles.PermissionsOf(role) : stored.Active ? Parse(stored.PermissionsJson) : [];
    }

    public static async Task<IReadOnlyList<string>> EffectiveAsync(ISession session, UserAccount account, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (account.Kind is not (AccountKind.Officer or AccountKind.Platform) || !Editable(session))
        {
            return Roles.PermissionsOf(account.Role);
        }

        var permissions = (await RolePermissionsAsync(session, account.Role, cancellationToken)).ToHashSet(StringComparer.Ordinal);

        // ADR-055: roles held on top of the main role add their permissions.
        if (await AttributesAsync(session, account.Id, cancellationToken) is { } access)
        {
            foreach (var extra in Parse(access.ExtraRolesJson).Where(r => r != account.Role))
            {
                permissions.UnionWith(await RolePermissionsAsync(session, extra, cancellationToken));
            }
        }

        var overrides = await session.Query<PermissionOverride>().Where(o => o.AccountId == account.Id && o.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var o in overrides.Where(o => o.ActiveAt(now)))
        {
            if (o.IsGrant)
            {
                permissions.Add(o.Permission);
            }
            else
            {
                permissions.Remove(o.Permission);
            }
        }

        return permissions.Order(StringComparer.Ordinal).ToList();
    }

    public static IReadOnlyList<string> Parse(string json) => JsonSerializer.Deserialize<List<string>>(json) ?? [];
}

/// <summary>
/// Role editor and per-person exceptions of one deployment (ADR-039, after AMAN's role and user permission pages).
/// A country administrator manages its node's roles, a platform administrator the home's. Guard rails: the
/// administrator role keeps staff and role management; no one changes their own exceptions; every change is audited.
/// </summary>
public sealed class SvcRoles(UnitOfWork unitOfWork, SvcAudit audit, TimeProvider timeProvider, string? countryCode)
{
    private static readonly System.Text.RegularExpressions.Regex Code = new("^[a-z][a-z0-9-]{1,39}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private bool Platform => countryCode is null;

    private AccountKind Kind => Platform ? AccountKind.Platform : AccountKind.Officer;

    public IReadOnlyList<PermissionModuleDescriptor> Catalogue() => PermissionCatalogue.Modules(Platform);

    public async Task<IReadOnlyList<RoleView>> ListAsync(CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var stored = await session.Query<StaffRole>().ToListAsync(cancellationToken);
        var holders = (await session.Query<UserAccount>().Where(a => a.Kind == Kind).Select(a => a.Role).ToListAsync(cancellationToken))
            .GroupBy(r => r, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var views = new List<RoleView>();
        foreach (var code in Roles.StaffRolesFor(Platform))
        {
            var row = stored.FirstOrDefault(r => r.Code == code);
            var (en, ar, description) = Roles.BuiltIn[code];
            views.Add(row is null
                ? new RoleView(code, en, ar, description, Roles.PermissionsOf(code), true, true, holders.GetValueOrDefault(code), null, null)
                : ToView(row, holders));
        }

        views.AddRange(stored.Where(r => !r.BuiltIn).OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => ToView(r, holders)));
        return views;
    }

    /// <summary>Roles a staff administrator may give: the built-in ones and active custom roles.</summary>
    public async Task<IReadOnlyList<string>> AssignableAsync(CancellationToken cancellationToken)
    {
        var custom = await unitOfWork.Session.Query<StaffRole>().Where(r => !r.BuiltIn && r.Active).Select(r => r.Code).ToListAsync(cancellationToken);
        return [.. Roles.StaffRolesFor(Platform), .. custom.Order(StringComparer.Ordinal)];
    }

    public async Task<RoleView> SaveAsync(string code, RoleInput input, string actor, CancellationToken cancellationToken)
    {
        code = (code ?? string.Empty).Trim().ToLowerInvariant();
        var builtIn = Roles.StaffRolesFor(Platform).Contains(code);
        if (!builtIn && (Roles.Exists(code) || code == Roles.Integration || !Code.IsMatch(code)))
        {
            throw ServiceProblemException.Invalid("code", "a role code is 2 to 40 lowercase letters, digits or hyphens and not a reserved role");
        }

        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 80 || input.NameAr is { Length: > 80 } || input.Description is { Length: > 500 })
        {
            throw ServiceProblemException.Invalid("name", "name of 1 to 80 characters, description at most 500");
        }

        var permissions = (input.Permissions ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (permissions.FirstOrDefault(p => !PermissionCatalogue.AppliesTo(p, Platform)) is { } unknown)
        {
            throw ServiceProblemException.Invalid("permissions", $"'{unknown}' is not a permission of this deployment");
        }

        if (code == Roles.AdminRoleFor(Platform) && (PermissionCatalogue.AdminFloor.Except(permissions).ToList() is { Count: > 0 } missing || !input.Active))
        {
            throw ServiceProblemException.Conflict("admin-floor", $"the administrator role keeps {string.Join(" and ", PermissionCatalogue.AdminFloor)} and stays active");
        }

        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var row = await session.Query<StaffRole>().SingleOrDefaultAsync(r => r.Code == code, cancellationToken);
        if (row is null)
        {
            row = StaffRole.Create(Guid.CreateVersion7(), code, input.Name.Trim(), input.NameAr?.Trim(), input.Description?.Trim(), JsonSerializer.Serialize(permissions), builtIn, actor, now);
            row.Active = builtIn || input.Active;
            await session.SaveAsync(row, cancellationToken);
        }
        else
        {
            if (!row.BuiltIn && !input.Active && await session.Query<UserAccount>().AnyAsync(a => a.Kind == Kind && a.Role == code && a.Active, cancellationToken))
            {
                throw ServiceProblemException.Conflict("role-in-use", "move the people who hold this role to another role first");
            }

            row.Name = row.BuiltIn ? row.Name : input.Name.Trim();
            row.NameAr = input.NameAr?.Trim();
            row.Description = input.Description?.Trim();
            row.PermissionsJson = JsonSerializer.Serialize(permissions);
            row.Active = row.BuiltIn || input.Active;
            row.UpdatedBy = actor;
            row.UpdatedAt = now;
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "role.saved", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(StaffRole), TargetId: code, Reason: $"{permissions.Count} permissions: {string.Join(", ", permissions)}"), cancellationToken);
        var holders = (await session.Query<UserAccount>().Where(a => a.Kind == Kind && a.Role == code).CountAsync(cancellationToken));
        return ToView(row, new Dictionary<string, int> { [code] = holders });
    }

    public async Task<AccessView> AccessAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var account = await StaffAsync(accountId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var overrides = await session.Query<PermissionOverride>().Where(o => o.AccountId == accountId).OrderByDescending(o => o.CreatedAt).ToListAsync(cancellationToken);
        return new AccessView(
            accountId,
            account.Role,
            await AccessResolver.RolePermissionsAsync(session, account.Role, cancellationToken),
            await AccessResolver.EffectiveAsync(session, account, now, cancellationToken),
            overrides.Select(o => ToView(o, now)).ToList(),
            AccessResolver.HasAttributes(session) ? ToView(await AccessResolver.AttributesAsync(session, accountId, cancellationToken)) : new AttributesView([], [], null, null, null, null, null, Supported: false));
    }

    /// <summary>
    /// ADR-055: sets a person's attribute rules: extra roles (assignable ones only), networks, access period and the
    /// highest risk level they may grant. Nobody sets their own; the administrator role cannot be given as an extra role
    /// (it changes the person's main role instead); every change is audited with the reason.
    /// </summary>
    public async Task<AttributesView> SetAttributesAsync(Guid accountId, AttributesInput input, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (!AccessResolver.HasAttributes(session))
        {
            throw ServiceProblemException.NotFound("attribute rules");
        }

        var account = await StaffAsync(accountId, cancellationToken);
        if (account.Id.ToString() == actor)
        {
            throw ServiceProblemException.Forbidden("self-administration", "you cannot change your own access; ask another administrator");
        }

        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length is < 3 or > 500)
        {
            throw ServiceProblemException.Invalid("reason", "record why, 3 to 500 characters");
        }

        var assignable = await AssignableAsync(cancellationToken);
        var roles = (input.ExtraRoles ?? []).Select(r => r.Trim()).Where(r => r.Length > 0 && r != account.Role).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (roles.Count > 10)
        {
            throw ServiceProblemException.Invalid("extraRoles", "at most 10 extra roles");
        }

        if (roles.FirstOrDefault(r => !assignable.Contains(r) || r == Roles.AdminRoleFor(Platform)) is { } badRole)
        {
            throw ServiceProblemException.Invalid("extraRoles", $"'{badRole}' cannot be held as an extra role");
        }

        var networks = (input.Networks ?? []).Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (networks.Count > SvcIntegrationClients.MaxNetworks)
        {
            throw ServiceProblemException.Invalid("networks", $"at most {SvcIntegrationClients.MaxNetworks} addresses or CIDR ranges");
        }

        if (networks.Select(SvcIntegrationClients.NetworkProblem).FirstOrDefault(p => p is not null) is { } problem)
        {
            throw ServiceProblemException.Invalid("networks", problem);
        }

        if (input.AccessFrom is { } from && input.AccessUntil is { } until && until <= from)
        {
            throw ServiceProblemException.Invalid("accessUntil", "the end must be after the start");
        }

        var risk = string.IsNullOrWhiteSpace(input.MaxGrantRisk) ? null : input.MaxGrantRisk.Trim();
        if (risk is not null && !Vnti.Core.Services.Assessments.RiskLevels.All.Contains(risk))
        {
            throw ServiceProblemException.Invalid("maxGrantRisk", "low, medium, high, critical or none");
        }

        var now = timeProvider.GetUtcNow();
        var row = await session.GetAsync<AccountAccess>(accountId, cancellationToken);
        if (row is null)
        {
            row = AccountAccess.Create(accountId, actor, now);
            await session.SaveAsync(row, cancellationToken);
        }

        row.ExtraRolesJson = JsonSerializer.Serialize(roles);
        row.NetworksJson = JsonSerializer.Serialize(networks);
        row.AccessFrom = input.AccessFrom;
        row.AccessUntil = input.AccessUntil;
        row.MaxGrantRisk = risk;
        row.UpdatedBy = actor;
        row.UpdatedAt = now;
        await audit.AppendAsync(session, new AuditEntry(actor, "access.attributes-set", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: accountId.ToString(),
            Reason: $"roles [{string.Join(", ", roles)}]; networks [{string.Join(", ", networks)}]; period {input.AccessFrom:O} to {input.AccessUntil:O}; max grant risk {risk ?? "none"}: {input.Reason.Trim()}"), cancellationToken);
        return ToView(row);
    }

    public async Task<OverrideView> AddOverrideAsync(Guid accountId, OverrideInput input, string actor, CancellationToken cancellationToken)
    {
        var account = await StaffAsync(accountId, cancellationToken);
        if (account.Id.ToString() == actor)
        {
            throw ServiceProblemException.Forbidden("self-administration", "you cannot change your own permissions; ask another administrator");
        }

        if (!PermissionCatalogue.AppliesTo(input.Permission, Platform))
        {
            throw ServiceProblemException.Invalid("permission", $"'{input.Permission}' is not a permission of this deployment");
        }

        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length is < 3 or > 500)
        {
            throw ServiceProblemException.Invalid("reason", "record why, 3 to 500 characters");
        }

        var now = timeProvider.GetUtcNow();
        var starts = input.StartsAt ?? now;
        if (input.EndsAt is { } ends && (ends <= starts || ends <= now))
        {
            throw ServiceProblemException.Invalid("ends-at", "the end must be after the start and in the future");
        }

        if (!input.Grant && account.Role == Roles.AdminRoleFor(Platform) && PermissionCatalogue.AdminFloor.Contains(input.Permission))
        {
            throw ServiceProblemException.Conflict("admin-floor", "an administrator's staff and role management cannot be denied; change their role instead");
        }

        var row = PermissionOverride.Create(Guid.CreateVersion7(), accountId, input.Permission, input.Grant, starts, input.EndsAt, input.Reason.Trim(), actor, now);
        await unitOfWork.Session.SaveAsync(row, cancellationToken);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, input.Grant ? "permission.granted" : "permission.denied", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: accountId.ToString(), Reason: $"{input.Permission} from {starts:O}{(input.EndsAt is null ? string.Empty : $" to {input.EndsAt:O}")}: {row.Reason}"), cancellationToken);
        return ToView(row, now);
    }

    public async Task RevokeOverrideAsync(Guid accountId, Guid overrideId, string actor, CancellationToken cancellationToken)
    {
        await StaffAsync(accountId, cancellationToken);
        if (accountId.ToString() == actor)
        {
            throw ServiceProblemException.Forbidden("self-administration", "you cannot change your own permissions; ask another administrator");
        }

        var row = await unitOfWork.Session.GetAsync<PermissionOverride>(overrideId, cancellationToken);
        if (row is null || row.AccountId != accountId)
        {
            throw ServiceProblemException.NotFound("exception");
        }

        if (row.RevokedAt is null)
        {
            row.RevokedAt = timeProvider.GetUtcNow();
            row.RevokedBy = actor;
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "permission.exception-revoked", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: accountId.ToString(), Reason: row.Permission), cancellationToken);
        }
    }

    private async Task<UserAccount> StaffAsync(Guid id, CancellationToken cancellationToken)
    {
        var account = await unitOfWork.Session.GetAsync<UserAccount>(id, cancellationToken);
        return account is not null && account.Kind == Kind ? account : throw ServiceProblemException.NotFound("staff account");
    }

    private static RoleView ToView(StaffRole r, IReadOnlyDictionary<string, int> holders) =>
        new(r.Code, r.Name, r.NameAr, r.Description, AccessResolver.Parse(r.PermissionsJson), r.BuiltIn, r.Active, holders.GetValueOrDefault(r.Code), r.UpdatedBy, r.UpdatedAt);

    private static AttributesView ToView(AccountAccess? a) => a is null
        ? new AttributesView([], [], null, null, null, null, null)
        : new AttributesView(AccessResolver.Parse(a.ExtraRolesJson), AccessResolver.Parse(a.NetworksJson), a.AccessFrom, a.AccessUntil, a.MaxGrantRisk, a.UpdatedBy, a.UpdatedAt);

    private static OverrideView ToView(PermissionOverride o, DateTimeOffset now) =>
        new(o.Id, o.AccountId, o.Permission, o.IsGrant, o.StartsAt, o.EndsAt, o.Reason, o.CreatedBy, o.CreatedAt, o.RevokedBy, o.RevokedAt, o.ActiveAt(now));
}
