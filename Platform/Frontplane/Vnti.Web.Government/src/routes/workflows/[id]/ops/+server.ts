import { json } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/**
 * The designer's calls while editing, made by the portal server with the officer's session: check the definition,
 * save the draft, and run a dry run. JSON in, JSON out; the node enforces products.manage on each.
 */
export const POST: RequestHandler = async ({ request, cookies, locals, params }) => {
	requirePermission(locals, P.productsManage);
	const body = (await request.json()) as { op: string; name?: string; definition?: unknown; script?: unknown };
	try {
		switch (body.op) {
			case 'validate':
				return json(await api.call(cookies, countryPath('/workflow/validate'), { method: 'POST', body: JSON.stringify({ definition: body.definition }) }));
			case 'save':
				return json(await api.call(cookies, countryPath(`/products/${params.id}`), { method: 'PUT', body: JSON.stringify({ name: body.name, definition: body.definition }) }));
			case 'dryRun':
				return json(await api.call(cookies, countryPath(`/products/${params.id}/dry-run`), { method: 'POST', body: JSON.stringify(body.script) }));
			default:
				return json({ error: 'unknown operation' }, { status: 400 });
		}
	} catch (e) {
		const status = e instanceof ApiError ? e.status : 500;
		return json({ error: e instanceof Error ? e.message : 'failed' }, { status });
	}
};
