import { error, redirect } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { fail } from '@sveltejs/kit';
import { homeApi } from '#lib/server/api.js';
import { can } from '#lib/permissions.js';

/**
 * ADR-052: a citizen profile page needs a signed-in staff account with one of the profile permissions. The home
 * service checks the same permission on the node's token; this only keeps the page from rendering for someone who
 * cannot use it.
 */
export function requireProfiles(locals: App.Locals, ...permissions: string[]) {
	const account = locals.account;
	if (!account) redirect(303, '/login');
	if (permissions.length && !permissions.some((p) => can(account, p))) error(403, 'Not allowed');
	return account;
}

/** A 401 from the home service after a failed refresh ends the session. */
export function onProfileSessionEnd(e: unknown): never {
	if (e instanceof ApiError && e.status === 401) redirect(303, '/login');
	throw e;
}

/** Posts to the home service and returns the form result the page shows. */
export async function homePost(cookies: Parameters<typeof homeApi.call>[0], path: string, body: unknown, done: string) {
	try {
		await homeApi.call(cookies, path, { method: 'POST', body: JSON.stringify(body) });
		return { done };
	} catch (e) {
		return fail(400, { error: message(e) });
	}
}
