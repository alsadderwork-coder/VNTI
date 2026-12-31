import { api, countryPath } from '#lib/server/api.js';
import { can, HP, P } from '#lib/permissions.js';
import type { MenuCounts, StaffNotifications } from '#lib/types.js';
import type { Cookies } from '@sveltejs/kit';

const any = (account: App.Locals['account'], permissions: string[]) => !!account && permissions.some((p) => can(account, p));

/** ADR-071: unread messages for the bell. A failure shows no count. */
export const unreadNotifications = async (account: App.Locals['account'], cookies: Cookies) =>
	any(account, [P.applicationsRead, P.citizensRead, HP.trustStore]) ? await api.call<StaffNotifications>(cookies, countryPath('/staff-notifications')).then((n) => n.unread).catch(() => 0) : 0;

/** ADR-098: cases and trips that wait for an officer: free ones and the person's own. A failure shows no numbers. */
export const menuCounts = async (account: App.Locals['account'], cookies: Cookies) =>
	any(account, [P.applicationsRead, P.citizensRead]) ? await api.call<MenuCounts>(cookies, countryPath('/applications/waiting')).catch(() => null) : null;
