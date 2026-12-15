import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import type { CaseSummary } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireCaseworker(locals);
	const status = url.searchParams.get('status') ?? '';
	const query = status ? `?status=${encodeURIComponent(status)}` : '';
	const cases = await api.call<CaseSummary[]>(cookies, countryPath(`/applications${query}`)).catch(onSessionEnd);
	return { cases, status };
};
