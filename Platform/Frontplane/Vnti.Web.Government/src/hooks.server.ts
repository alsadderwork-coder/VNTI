import type { Handle } from '@sveltejs/kit/hooks';
import { direction, localeCookie, resolveLocale } from '@vnti/ui/i18n';
import { resolveRail, resolveTheme, sidebarCookie, themeCookie } from '@vnti/ui/theme';
import { api, homeApi } from '#lib/server/api.js';

export const handle: Handle = async ({ event, resolve }) => {
	event.locals.account = api.account(event.cookies) ?? null;
	event.locals.profileAccount = homeApi.account(event.cookies) ?? null;
	const locale = resolveLocale(event.cookies.get(localeCookie), event.request.headers.get('accept-language'));
	event.locals.locale = locale;
	const theme = resolveTheme(event.cookies.get(themeCookie));
	event.locals.theme = theme;
	event.locals.rail = resolveRail(event.cookies.get(sidebarCookie));
	const response = await resolve(event, {
		transformPageChunk: ({ html }) => html.replace('%vnti.lang%', locale).replace('%vnti.dir%', direction(locale)).replace('%vnti.theme%', theme)
	});
	response.headers.set('x-frame-options', 'DENY');
	response.headers.set('referrer-policy', 'same-origin');
	return response;
};
