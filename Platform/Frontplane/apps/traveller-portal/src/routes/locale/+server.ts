import { redirect } from '@sveltejs/kit';
import { isLocale, localeCookie } from '@vnti/ui/i18n';
import { api } from '#lib/server/api.js';
import type { RequestHandler } from './$types';

/**
 * Switches the interface language and returns to the same page (same-origin paths only). A signed-in
 * traveller's notification language follows the choice (FR-NOT-002); a failure there does not block it.
 */
export const GET: RequestHandler = async ({ url, cookies, locals }) => {
	const lang = url.searchParams.get('lang');
	if (isLocale(lang)) {
		cookies.set(localeCookie, lang, { path: '/', httpOnly: false, sameSite: 'lax', maxAge: 60 * 60 * 24 * 365 });
		if (locals.account) await api.call(cookies, '/api/traveller/language', { method: 'PUT', body: JSON.stringify({ language: lang }) }).catch(() => undefined);
	}
	const next = url.searchParams.get('next') ?? '/';
	redirect(303, next.startsWith('/') && !next.startsWith('//') ? next : '/');
};
