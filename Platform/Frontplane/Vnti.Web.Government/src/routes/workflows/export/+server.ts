import { error } from '@sveltejs/kit';
import { api, country, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/** ADR-045: a workflow package (product versions and the block versions they use) as a JSON download. */
export const GET: RequestHandler = async ({ locals, cookies, url }) => {
	requirePermission(locals, P.productsManage);
	const productVersions = url.searchParams.getAll('product');
	const blockVersions = url.searchParams.getAll('block');
	if (!productVersions.length && !blockVersions.length) error(400, 'Choose at least one version.');
	const pkg = await api
		.call<unknown>(cookies, countryPath('/workflow/packages/export'), { method: 'POST', body: JSON.stringify({ productVersions, blockVersions }) })
		.catch(onSessionEnd);
	return new Response(JSON.stringify(pkg, null, 2), {
		headers: {
			'content-type': 'application/json; charset=utf-8',
			'content-disposition': `attachment; filename="vnti-workflows-${country}-${new Date().toISOString().slice(0, 10)}.json"`
		}
	});
};
