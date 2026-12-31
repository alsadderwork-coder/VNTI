import { error } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import type { RequestHandler } from './$types';

/** ADR-097: the page was left; the case is free again when nothing was done on it. */
export const POST: RequestHandler = async ({ locals, cookies, params, request }) => {
	requireCaseworker(locals);
	try {
		await api.call(cookies, countryPath(`/applications/${params.id}/leave`), { method: 'POST', body: JSON.stringify({ activeAt: String((await request.json())?.activeAt ?? '') }) });
		return new Response(null, { status: 204 });
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
