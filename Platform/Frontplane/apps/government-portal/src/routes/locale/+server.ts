import { redirect } from '@sveltejs/kit';
import { isLocale, localeCookie } from '@vnti/ui/i18n';
import type { RequestHandler } from './$types';

/** Switches the interface language and returns to the same page (same-origin paths only). */
export const GET: RequestHandler = ({ url, cookies }) => {
	const lang = url.searchParams.get('lang');
	if (isLocale(lang)) cookies.set(localeCookie, lang, { path: '/', httpOnly: false, sameSite: 'lax', maxAge: 60 * 60 * 24 * 365 });
	const next = url.searchParams.get('next') ?? '/';
	redirect(303, next.startsWith('/') && !next.startsWith('//') ? next : '/');
};
