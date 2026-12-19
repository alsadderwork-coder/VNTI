import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import { loadSettlement, period } from '#lib/server/report.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireConfiguration(locals);
	const p = await period(url);
	const report = await loadSettlement(cookies, p.query).catch(onSessionEnd);
	return { report, from: p.from, to: p.to, range: p.range, query: p.query };
};
