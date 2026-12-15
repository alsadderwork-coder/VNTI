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

/** Like requireAccount, but returns to this page after sign-in (same-origin path only). */
export function requireAccountFor(locals: App.Locals, url: URL) {
	if (!locals.account) redirect(303, `/login?next=${encodeURIComponent(url.pathname + url.search)}`);
	return locals.account;
}

/** A post-sign-in destination: a path on this site, never another origin. */
export function safeNext(value: string | null | undefined): string | null {
	return value && value.startsWith('/') && !value.startsWith('//') && !value.includes('\\') ? value : null;
}
