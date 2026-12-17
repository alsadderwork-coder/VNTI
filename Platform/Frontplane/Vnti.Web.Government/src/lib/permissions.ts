/**
 * Permission codes as the node issues them (Vnti.Core Permissions.cs). Navigation and page guards use the
 * account's effective permissions (role plus per-person exceptions, ADR-039); the API enforces the same codes.
 */
export const P = {
	applicationsRead: 'applications.read',
	applicationsDecide: 'applications.decide',
	authorisationsManage: 'authorisations.manage',
	crossBorderRequest: 'cross-border.request',
	crossBorderDecide: 'cross-border.decide',
	homeAttestationDecide: 'home-attestation.decide',
	paymentsRefund: 'payments.refund',
	productsManage: 'products.manage',
	verifiersManage: 'verifiers.manage',
	notificationsManage: 'notifications.manage',
	auditRead: 'audit.read',
	reportsRead: 'reports.read',
	integrationsManage: 'integrations.manage',
	usersManage: 'users.manage',
	rolesManage: 'roles.manage',
	settingsManage: 'settings.manage',
	integrationClientsManage: 'integration-clients.manage',
	workflowControl: 'workflow.control'
} as const;

/**
 * Permission codes of the country's home service (ADR-052), held by citizen profile staff. They are checked against
 * the home session's account only: a code that also exists on the node (audit.read, users.manage) means nothing across.
 */
export const HP = {
	staff: 'platform.staff',
	duplicateReview: 'dedup.review',
	dataRequestsDecide: 'data-requests.decide',
	trustStoreManage: 'trust-store.manage',
	usersManage: 'users.manage',
	auditRead: 'audit.read'
} as const;

/** What the built-in roles held before sign-in returned permissions; used only for a session cookie from before. */
const legacy: Record<string, string[]> = {
	officer: [P.applicationsRead, P.applicationsDecide, P.crossBorderRequest],
	supervisor: [
		P.applicationsRead, P.applicationsDecide, P.authorisationsManage, P.paymentsRefund, P.productsManage, P.verifiersManage, P.notificationsManage,
		P.auditRead, P.reportsRead, P.crossBorderRequest, P.crossBorderDecide, P.integrationsManage, P.homeAttestationDecide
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

export const can = (account: Account, permission: string) => permissionsOf(account).has(permission);
