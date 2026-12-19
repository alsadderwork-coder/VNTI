import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import { loadReport, period } from '#lib/server/report.js';
import { api, countryPath } from '#lib/server/api.js';
import type { AdapterDeclaration, AdapterHealth } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireConfiguration(locals);
	const p = await period(url);
	const [report, adapters, health] = await Promise.all([
		loadReport(cookies, p.query),
		api.call<AdapterDeclaration[]>(cookies, countryPath('/integrations')),
		api.call<AdapterHealth[]>(cookies, countryPath('/integrations/health'))
	]).catch(onSessionEnd);
	return { report, adapters, health: Object.fromEntries(health.map((h) => [h.adapterId, h])), from: p.from, to: p.to, range: p.range, query: p.query };
};
