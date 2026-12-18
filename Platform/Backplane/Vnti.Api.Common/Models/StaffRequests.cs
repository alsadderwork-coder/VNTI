

namespace Vnti.Api.Common.Models;

public sealed record InviteStaffRequest(string Email, string DisplayName, string Role);

public sealed record ChangeStaffRoleRequest(string Role, string Reason);

public sealed record SetStaffActiveRequest(bool Active, string Reason);

public sealed record AcceptInvitationRequest(string Email, string Code, string Password);

/// <summary>ADR-063 (walkthrough item 1): asks for a password reset code. The answer is the same whether or not the address has an account.</summary>
public sealed record ForgotPasswordRequest(string Email);

/// <summary>ADR-063: sets a new password with the single-use code from the e-mail.</summary>
public sealed record ResetPasswordRequest(string Email, string Code, string Password);
