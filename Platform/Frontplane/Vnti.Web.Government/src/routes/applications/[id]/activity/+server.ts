import { error, json } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import type { CaseClaim } from '#lib/types.js';
import type { RequestHandler } from './$types';

/** ADR-092: the person still works on the page. The page asks at most once a minute. */
export const POST: RequestHandler = async ({ locals, cookies, params, request }) => {
	requireCaseworker(locals);
	try {
		return json(await api.call<CaseClaim>(cookies, countryPath(`/applications/${params.id}/activity`), { method: 'POST', body: JSON.stringify({ edited: (await request.json())?.edited === true }) }));
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
