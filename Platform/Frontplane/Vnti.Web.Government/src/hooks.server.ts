import type { Handle } from '@sveltejs/kit/hooks';
import { direction, localeCookie, resolveLocale } from '@vnti/ui/i18n';
import { resolveRail, resolveTheme, sidebarCookie, themeCookie } from '@vnti/ui/theme';
import { withClientAddress } from '@vnti/bff';
import { api } from '#lib/server/api.js';

export const handle: Handle = async ({ event, resolve }) => {
	event.locals.account = api.account(event.cookies) ?? null;
	const locale = resolveLocale(event.cookies.get(localeCookie), event.request.headers.get('accept-language'));
	event.locals.locale = locale;
	const theme = resolveTheme(event.cookies.get(themeCookie));
	event.locals.theme = theme;
	event.locals.rail = resolveRail(event.cookies.get(sidebarCookie));
	// ADR-055: API calls made for this request carry the browser's address, for the staff network rules.
	let address: string | undefined;
	try {
		address = event.getClientAddress();
	} catch {
		address = undefined;
	}
	const response = await withClientAddress(address, () =>
		resolve(event, {
			transformPageChunk: ({ html }) => html.replace('%vnti.lang%', locale).replace('%vnti.dir%', direction(locale)).replace('%vnti.theme%', theme)
		})
	);
	// Only the document viewer's files (documentResponse) may be framed, and only by this portal.
	if (!response.headers.has('x-frame-options')) response.headers.set('x-frame-options', 'DENY');
	response.headers.set('referrer-policy', 'same-origin');
	return response;
};
