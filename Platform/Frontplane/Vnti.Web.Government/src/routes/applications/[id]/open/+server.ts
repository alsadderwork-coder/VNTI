import { error, json } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import type { CaseClaim } from '#lib/types.js';
import type { RequestHandler } from './$types';

/** ADR-092: the page of a case or a trip was opened; claims the case when it waits for an officer. Never a GET, so a link preview claims nothing. */
export const POST: RequestHandler = async ({ locals, cookies, params }) => {
	requireCaseworker(locals);
	try {
		return json(await api.call<CaseClaim>(cookies, countryPath(`/applications/${params.id}/open`), { method: 'POST' }));
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
