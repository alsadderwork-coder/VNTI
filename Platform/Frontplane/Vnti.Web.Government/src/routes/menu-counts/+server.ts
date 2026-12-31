import { json } from '@sveltejs/kit';
import { menuCounts, unreadNotifications } from '#lib/server/menu-counts.js';
import type { RequestHandler } from './$types';

/** ADR-098: the numbers of the menu. A page that only stands open must not keep its session alive, so nothing is asked once the access token has ended. */
export const GET: RequestHandler = async ({ locals, cookies }) => {
	if (!locals.account || !cookies.get('vnti_at')) return new Response(null, { status: 204 });
	const [counts, unread] = await Promise.all([menuCounts(locals.account, cookies), unreadNotifications(locals.account, cookies)]);
	return json({ counts, unread }, { headers: { 'cache-control': 'no-store' } });
};
