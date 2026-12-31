import { loadBranding } from '@vnti/ui/branding';
import { api, country, countryPath } from '#lib/server/api.js';
import { can, HP, P } from '#lib/permissions.js';
import type { StaffNotifications } from '#lib/types.js';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = async ({ locals, cookies }) => ({
	account: locals.account,
	country,
	locale: locals.locale,
	theme: locals.theme,
	rail: locals.rail,
	branding: await loadBranding(process.env.NODE_API_URL ?? 'http://localhost:5201'),
	// ADR-071: unread messages from workflow Notification steps, for the bell. A failure shows no count.
	unreadNotifications: locals.account && [P.applicationsRead, P.citizensRead, HP.trustStore].some((p) => can(locals.account, p))
		? await api.call<StaffNotifications>(cookies, countryPath('/staff-notifications')).then((n) => n.unread).catch(() => 0)
		: 0
});
