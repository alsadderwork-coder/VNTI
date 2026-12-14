import { error } from '@sveltejs/kit';
import { requireAccount } from './guard.js';

/** Supervisor-only pages. The API enforces the same permissions; this only avoids showing a dead page. */
export function requireSupervisor(locals: App.Locals) {
	const account = requireAccount(locals);
	if (account.role !== 'supervisor') error(403, 'Supervisor role required.');
	return account;
}
