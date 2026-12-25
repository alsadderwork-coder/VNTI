import type { Handle } from '@sveltejs/kit/hooks';
import type { RequestEvent } from '@sveltejs/kit';
import { direction, localeCookie, resolveLocale } from '@vnti/ui/i18n';
import { resolveRail, resolveTheme, sidebarCookie, themeCookie } from '@vnti/ui/theme';
import { ApiError } from '@vnti/bff';
import { api } from '#lib/server/api.js';

/**
 * ADR-079: the menu follows the server's answer, not the browser's cookies, which stay for hours after the session ended
 * or the stack was reset. A service that does not answer ends nothing: the pages say so themselves.
 */
async function checkSession(event: RequestEvent) {
	try {
		event.locals.applied = (await api.call<{ applied: boolean }>(event.cookies, '/api/traveller/session')).applied;
	} catch (error) {
		if (!(error instanceof ApiError && error.status === 401)) return;
		api.clear(event.cookies);
		event.locals.account = null;
	}
}

export const handle: Handle = async ({ event, resolve }) => {
	event.locals.account = api.account(event.cookies) ?? null;
	event.locals.applied = null;
	if (event.locals.account && event.url.pathname !== '/logout') await checkSession(event);
	const locale = resolveLocale(event.cookies.get(localeCookie), event.request.headers.get('accept-language'));
	event.locals.locale = locale;
	const theme = resolveTheme(event.cookies.get(themeCookie));
	event.locals.theme = theme;
	event.locals.rail = resolveRail(event.cookies.get(sidebarCookie));
	const response = await resolve(event, {
		transformPageChunk: ({ html }) => html.replace('%vnti.lang%', locale).replace('%vnti.dir%', direction(locale)).replace('%vnti.theme%', theme)
	});
	// Only the document viewer's files (documentResponse) may be framed, and only by this portal.
	if (!response.headers.has('x-frame-options')) response.headers.set('x-frame-options', 'DENY');
	response.headers.set('referrer-policy', 'same-origin');
	return response;
};
