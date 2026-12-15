using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Common;

public sealed record InviteStaffRequest(string Email, string DisplayName, string Role);

public sealed record ChangeStaffRoleRequest(string Role, string Reason);

public sealed record SetStaffActiveRequest(bool Active, string Reason);

public sealed record AcceptInvitationRequest(string Email, string Code, string Password);

/// <summary>Staff administration routes shared by the home (platform staff) and each node (officers).</summary>
public static class StaffEndpoints
{
    public static void MapStaffAdministration(this RouteGroupBuilder group)
    {
        group.MapGet("/users", async (SvcStaffAccounts svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.UsersManage);
        group.MapPost("/users", async (InviteStaffRequest input, ClaimsPrincipal user, SvcStaffAccounts svc, CancellationToken ct) =>
            Results.Ok(await svc.InviteAsync(input.Email, input.DisplayName, input.Role, user.Subject(), ct)))
            .RequirePermission(Permissions.UsersManage);
        group.MapPost("/users/{id:guid}/role", async (Guid id, ChangeStaffRoleRequest input, ClaimsPrincipal user, SvcStaffAccounts svc, CancellationToken ct) =>
            Results.Ok(await svc.ChangeRoleAsync(id, input.Role, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.UsersManage);
        group.MapPost("/users/{id:guid}/active", async (Guid id, SetStaffActiveRequest input, ClaimsPrincipal user, SvcStaffAccounts svc, CancellationToken ct) =>
            Results.Ok(await svc.SetActiveAsync(id, input.Active, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.UsersManage);
        group.MapPost("/users/{id:guid}/unlock", async (Guid id, ClaimsPrincipal user, SvcStaffAccounts svc, CancellationToken ct) =>
            Results.Ok(await svc.UnlockAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.UsersManage);
        group.MapPost("/users/{id:guid}/reinvite", async (Guid id, ClaimsPrincipal user, SvcStaffAccounts svc, CancellationToken ct) =>
            Results.Ok(await svc.ReissueInvitationAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.UsersManage);
    }

    /// <summary>Anonymous, rate-limited with the sign-in routes it is mapped beside.</summary>
    public static void MapAcceptInvitation(this RouteGroupBuilder auth, string path) =>
        auth.MapPost(path, async (AcceptInvitationRequest input, SvcStaffAccounts svc, CancellationToken ct) =>
            await svc.AcceptInvitationAsync(input.Email, input.Code, input.Password, ct)
                ? Results.NoContent()
                : Results.Json(new { error = "invitation code is wrong or expired" }, statusCode: StatusCodes.Status400BadRequest));
}
