

namespace Vnti.Api.Common.Models;

public sealed record InviteStaffRequest(string Email, string DisplayName, string Role);

public sealed record ChangeStaffRoleRequest(string Role, string Reason);

public sealed record SetStaffActiveRequest(bool Active, string Reason);

public sealed record AcceptInvitationRequest(string Email, string Code, string Password);
