import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { RequestHandler } from './$types';

/** Download of everything the home service keeps about the traveller (FR-AUD-007 access and export). */
export const GET: RequestHandler = async ({ locals, cookies, url }) => {
	requireAccount(locals, new URL('/data', url));
	const data = await api.call<unknown>(cookies, '/api/traveller/data-export').catch(onSessionEnd);
	return new Response(JSON.stringify(data, null, 2), {
		headers: {
			'content-type': 'application/json; charset=utf-8',
			'content-disposition': 'attachment; filename="vnti-my-data.json"',
			'cache-control': 'no-store'
		}
	});
};
