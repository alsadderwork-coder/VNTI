import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import type { CaseSummary } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireCaseworker(locals);
	const status = url.searchParams.get('status') ?? '';
	const pageNumber = Math.max(1, Number(url.searchParams.get('page')) || 1);
	const size = 50;
	const query = new URLSearchParams({ page: String(pageNumber), size: String(size) });
	if (status) query.set('status', status);
	const { items: cases, total } = await api.paged<CaseSummary>(cookies, countryPath(`/applications?${query}`)).catch(onSessionEnd);
	return { cases, status, paging: { page: pageNumber, size, total } };
};
