import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { CaseSummary } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals);
	const status = url.searchParams.get('status') ?? '';
	const query = status ? `?status=${encodeURIComponent(status)}` : '';
	const cases = await api.call<CaseSummary[]>(cookies, countryPath(`/applications${query}`)).catch(onSessionEnd);
	return { cases, status };
};
