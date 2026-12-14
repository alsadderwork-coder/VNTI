import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import { loadReport, period } from '#lib/server/report.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireConfiguration(locals);
	const p = period(url);
	return { report: await loadReport(cookies, p.query).catch(onSessionEnd), from: p.from, to: p.to, query: p.query };
};
