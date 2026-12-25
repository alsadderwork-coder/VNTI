import { redirect } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';

/** Sends a signed-out visitor to the sign-in page, and from there back to this page (same-origin path only). */
export function requireAccount(locals: App.Locals, url: URL) {
	// A form action ("?/name") is not a page to come back to.
	if (!locals.account) redirect(303, `/login?next=${encodeURIComponent(url.pathname + (url.search.startsWith('?/') ? '' : url.search))}`);
	return locals.account;
}

/** A 401 from the API after a failed refresh means the session ended. */
export function onSessionEnd(error: unknown): never {
	if (error instanceof ApiError && error.status === 401) redirect(303, '/login');
	throw error;
}

/** A post-sign-in destination: a path on this site, never another origin. */
export function safeNext(value: string | null | undefined): string | null {
	return value && value.startsWith('/') && !value.startsWith('//') && !value.includes('\\') ? value : null;
}
