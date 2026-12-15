import { error } from '@sveltejs/kit';
import { requireAccount } from './guard.js';

/** Supervisor-only pages. The API enforces the same permissions; this only avoids showing a dead page. */
export function requireSupervisor(locals: App.Locals) {
	return requireRole(locals, 'supervisor');
}

/** Configuration pages a supervisor or the country administrator may open (products, verifiers, audit, dashboard). */
export function requireConfiguration(locals: App.Locals) {
	return requireRole(locals, 'supervisor', 'country-admin');
}

/** Staff administration: country administrator only (FR-ADM-001). */
export function requireCountryAdmin(locals: App.Locals) {
	return requireRole(locals, 'country-admin');
}

/** Case pages: officers and supervisors. A country administrator has no access to case content. */
export function requireCaseworker(locals: App.Locals) {
	return requireRole(locals, 'officer', 'supervisor');
}

function requireRole(locals: App.Locals, ...roles: string[]) {
	const account = requireAccount(locals);
	if (!roles.includes(account.role)) error(403, `This page needs the ${roles.join(' or ')} role.`);
	return account;
}
