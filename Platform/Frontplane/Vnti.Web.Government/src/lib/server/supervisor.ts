import { error } from '@sveltejs/kit';
import { requireAccount } from './guard.js';
import { P, can } from '#lib/permissions.js';

/**
 * Page guards by permission (ADR-039: roles are editable, so pages never test a role name). The API enforces the
 * same permissions; these only avoid showing a page whose calls would all be refused.
 */
export function requirePermission(locals: App.Locals, ...permissions: string[]) {
	const account = requireAccount(locals);
	if (!permissions.some((p) => can(account, p))) error(403, `This page needs the ${permissions.join(' or ')} permission.`);
	return account;
}

/** Supervisor pages: authorisations, country requests, home attestations. */
export const requireSupervisor = (locals: App.Locals) => requirePermission(locals, P.authorisationsManage, P.crossBorderDecide, P.homeAttestationDecide);

/** Configuration pages (products, verifiers, audit, dashboard). */
export const requireConfiguration = (locals: App.Locals) => requirePermission(locals, P.auditRead, P.productsManage);

/** Staff administration (FR-ADM-001). */
export const requireCountryAdmin = (locals: App.Locals) => requirePermission(locals, P.usersManage);

/** Case pages. A country administrator holds no case permission. */
export const requireCaseworker = (locals: App.Locals) => requirePermission(locals, P.applicationsRead);
