import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import { loadReport, period } from '#lib/server/report.js';
import { api, countryPath } from '#lib/server/api.js';
import type { AdapterDeclaration } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireConfiguration(locals);
	const p = period(url);
	const [report, adapters] = await Promise.all([
		loadReport(cookies, p.query),
		api.call<AdapterDeclaration[]>(cookies, countryPath('/integrations'))
	]).catch(onSessionEnd);
	return { report, adapters, from: p.from, to: p.to, query: p.query };
};
