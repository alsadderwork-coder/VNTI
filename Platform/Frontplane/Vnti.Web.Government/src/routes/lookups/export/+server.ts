import { error } from '@sveltejs/kit';
import { api, countryPath } from '#lib/server/api.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/** ADR-072: one lookup (?codes=purpose) or the whole library as a JSON package file, through the portal's session. */
export const GET: RequestHandler = async ({ locals, cookies, url }) => {
	requirePermission(locals, P.productsManage);
	const codes = (url.searchParams.get('codes') ?? '').split(',').map((c) => c.trim()).filter((c) => /^[a-z][a-z0-9-]{0,39}$/.test(c));
	const pkg = await api.call<unknown>(cookies, countryPath(`/lookups/export${codes.length ? `?codes=${encodeURIComponent(codes.join(','))}` : ''}`)).catch(() => error(404, 'Lookup not found.'));
	const stamp = new Date().toISOString().slice(0, 10);
	const name = codes.length === 1 ? `lookup-${codes[0]}-${stamp}.json` : `lookups-${stamp}.json`;
	return new Response(JSON.stringify(pkg, null, 2), { headers: { 'content-type': 'application/json; charset=utf-8', 'content-disposition': `attachment; filename="${name}"` } });
};
