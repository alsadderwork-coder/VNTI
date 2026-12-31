import { loadBranding } from '@vnti/ui/branding';
import { country } from '#lib/server/api.js';
import { menuCounts, unreadNotifications } from '#lib/server/menu-counts.js';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = async ({ locals, cookies }) => {
	const [branding, unread, counts] = await Promise.all([
		loadBranding(process.env.NODE_API_URL ?? 'http://localhost:5201'),
		unreadNotifications(locals.account, cookies),
		menuCounts(locals.account, cookies)
	]);
	return { account: locals.account, country, locale: locals.locale, theme: locals.theme, rail: locals.rail, branding, unreadNotifications: unread, counts };
};
