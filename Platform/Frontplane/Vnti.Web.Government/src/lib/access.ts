/** Role editor and per-person exceptions (ADR-039), as the node returns them. */
export type PermissionDescriptor = { code: string; module: string; en: string; ar: string; node: boolean; home: boolean; integrationAssignable: boolean };
export type PermissionModule = { code: string; en: string; ar: string; permissions: PermissionDescriptor[] };
export type RoleView = { code: string; name: string; nameAr?: string | null; description?: string | null; permissions: string[]; builtIn: boolean; active: boolean; holders: number; updatedBy?: string | null; updatedAt?: string | null };
export type OverrideView = { id: string; accountId: string; permission: string; grant: boolean; startsAt: string; endsAt?: string | null; reason: string; createdBy: string; createdAt: string; revokedBy?: string | null; revokedAt?: string | null; activeNow: boolean };
/** ADR-055: attribute rules on a staff account; empty lists and nulls mean no rule. */
export type AttributesView = { extraRoles: string[]; networks: string[]; accessFrom?: string | null; accessUntil?: string | null; maxGrantRisk?: string | null; updatedBy?: string | null; updatedAt?: string | null; supported: boolean };
export type AccessView = { accountId: string; role: string; rolePermissions: string[]; effective: string[]; overrides: OverrideView[]; attributes?: AttributesView | null };
