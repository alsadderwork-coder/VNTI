import { json } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/** Saves a block draft from the designer. */
export const POST: RequestHandler = async ({ request, cookies, locals, params }) => {
	requirePermission(locals, P.productsManage);
	const body = await request.json();
	try {
		return json(await api.call(cookies, countryPath(`/workflow/blocks/${params.id}`), { method: 'PUT', body: JSON.stringify(body) }));
	} catch (e) {
		return json({ error: e instanceof Error ? e.message : 'failed' }, { status: e instanceof ApiError ? e.status : 500 });
	}
};
