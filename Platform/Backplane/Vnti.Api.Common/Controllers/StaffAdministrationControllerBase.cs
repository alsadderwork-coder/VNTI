using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common.Models;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Common.Controllers;

/// <summary>Actions shared by the node and home mounts; the subclasses give the route and filters.</summary>
[ApiController]
public abstract class StaffAdministrationControllerBase : ControllerBase
{
    [HttpGet("users")]
    [RequiredPermission(Permissions.UsersManage)]
    public async Task<IResult> List([FromServices] SvcStaffAccounts svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpPost("users")]
    [RequiredPermission(Permissions.UsersManage)]
    public async Task<IResult> Invite([FromBody] InviteStaffRequest input, [FromServices] SvcStaffAccounts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.InviteAsync(input.Email, input.DisplayName, input.Role, user.Subject(), ct));
    }

    [HttpPost("users/{id:guid}/role")]
    [RequiredPermission(Permissions.UsersManage)]
    public async Task<IResult> ChangeRole([FromRoute] Guid id, [FromBody] ChangeStaffRoleRequest input, [FromServices] SvcStaffAccounts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ChangeRoleAsync(id, input.Role, input.Reason, user.Subject(), ct));
    }

    [HttpPost("users/{id:guid}/active")]
    [RequiredPermission(Permissions.UsersManage)]
    public async Task<IResult> SetActive([FromRoute] Guid id, [FromBody] SetStaffActiveRequest input, [FromServices] SvcStaffAccounts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SetActiveAsync(id, input.Active, input.Reason, user.Subject(), ct));
    }

    [HttpPost("users/{id:guid}/unlock")]
    [RequiredPermission(Permissions.UsersManage)]
    public async Task<IResult> Unlock([FromRoute] Guid id, [FromServices] SvcStaffAccounts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UnlockAsync(id, user.Subject(), ct));
    }

    [HttpPost("users/{id:guid}/reinvite")]
    [RequiredPermission(Permissions.UsersManage)]
    public async Task<IResult> ReissueInvitation([FromRoute] Guid id, [FromServices] SvcStaffAccounts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReissueInvitationAsync(id, user.Subject(), ct));
    }
}
