/**
 * Permission codes as the node issues them (Vnti.Core Permissions.cs). Navigation and page guards use the
 * account's effective permissions (role plus per-person exceptions, ADR-039); the API enforces the same codes.
 */
export const P = {
	applicationsRead: 'applications.read',
	applicationsDecide: 'applications.decide',
	/** ADR-095: the country's own citizens, apart from the foreign applicants above. */
	citizensRead: 'citizens.read',
	citizensDecide: 'citizens.decide',
	applicationsSupervise: 'applications.supervise',
	authorisationsManage: 'authorisations.manage',
	crossBorderRequest: 'cross-border.request',
	crossBorderDecide: 'cross-border.decide',
	productsManage: 'products.manage',
	verifiersManage: 'verifiers.manage',
	notificationsManage: 'notifications.manage',
	auditRead: 'audit.read',
	reportsRead: 'reports.read',
	integrationsManage: 'integrations.manage',
	connectionsManage: 'connections.manage',
	usersManage: 'users.manage',
	rolesManage: 'roles.manage',
	settingsManage: 'settings.manage',
	integrationClientsManage: 'integration-clients.manage',
	workflowControl: 'workflow.control'
} as const;

/**
 * ADR-052: citizen profile permissions of the country's staff accounts. The home service maps each one to its own
 * permission when it accepts the account's token; the node's own codes (audit.read, users.manage) never open it.
 */
export const HP = {
	duplicates: 'profiles.duplicates',
	dataRequests: 'profiles.data-requests',
	trustStore: 'profiles.trust-store',
	pkdSync: 'profiles.pkd-sync',
	audit: 'profiles.audit',
	integrations: 'profiles.integrations',
	trips: 'profiles.trips'
} as const;

/** What the built-in roles held before sign-in returned permissions; used only for a session cookie from before. */
const legacy: Record<string, string[]> = {
	officer: [P.applicationsRead, P.applicationsDecide, P.citizensRead, P.citizensDecide, P.crossBorderRequest],
	supervisor: [
		P.applicationsRead, P.applicationsDecide, P.citizensRead, P.citizensDecide, P.authorisationsManage, P.productsManage, P.verifiersManage, P.notificationsManage,
		P.auditRead, P.reportsRead, P.crossBorderRequest, P.crossBorderDecide, P.integrationsManage
	],
	'country-admin': [
		P.usersManage, P.productsManage, P.verifiersManage, P.notificationsManage, P.auditRead, P.reportsRead, P.integrationsManage, P.rolesManage,
		P.settingsManage, P.integrationClientsManage
	]
};

type Account = { role: string; permissions?: string[] } | null | undefined;

export function permissionsOf(account: Account): Set<string> {
	if (!account) return new Set();
	return new Set(account.permissions ?? legacy[account.role] ?? []);
}

/** What the API opens an address with: the case permissions open with either kind, and the case itself is checked after. */
const opensWith: Record<string, string> = { [P.applicationsRead]: P.citizensRead, [P.applicationsDecide]: P.citizensDecide };

export const can = (account: Account, permission: string) => {
	const held = permissionsOf(account);
	return held.has(permission) || held.has(opensWith[permission] ?? permission);
};

/** Whether the person may decide a case of this kind (ADR-095). */
export const mayDecide = (account: Account, kind: string | null | undefined) => permissionsOf(account).has(kind === 'citizens' ? P.citizensDecide : P.applicationsDecide);
