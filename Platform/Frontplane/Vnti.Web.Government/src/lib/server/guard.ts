import { redirect } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';

/** Sends a signed-out visitor to the sign-in page. */
export function requireAccount(locals: App.Locals) {
	if (!locals.account) redirect(303, '/login');
	return locals.account;
}

/** A 401 from the API after a failed refresh means the session ended. */
export function onSessionEnd(error: unknown): never {
	if (error instanceof ApiError && error.status === 401) redirect(303, '/login');
	throw error;
}
