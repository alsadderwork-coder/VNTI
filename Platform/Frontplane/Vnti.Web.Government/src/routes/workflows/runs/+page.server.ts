import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import type { PageServerLoad } from './$types';

export type RunSummary = { id: string; applicationId: string; applicationNumber: string; productCode: string; productVersion: number; status: string; currentStepId: string; startedAt: string; updatedAt: string };

/** ADR-038 C10: runs of this node, paged and filtered, without personal data. */
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requirePermission(locals, P.applicationsRead);
	const query = new URLSearchParams();
	for (const key of ['product', 'status', 'step', 'page']) {
		const value = url.searchParams.get(key);
		if (value) query.set(key, value);
	}
	// OP item 1: the country's local days; the last 30 days when the page opens.
	const { range, valid, from, to } = await listRange(url);
	const empty = { items: [] as RunSummary[], total: 0, page: 1, size: 25 };
	if (!valid) return { runs: empty, filter: Object.fromEntries(url.searchParams), range };
	query.set('from', from);
	query.set('to', to);
	query.set('size', '25');
	try {
		const runs = await api.call<{ items: RunSummary[]; total: number; page: number; size: number }>(cookies, countryPath(`/workflow/runs?${query}`));
		return { runs, filter: Object.fromEntries(url.searchParams), range };
	} catch (e) {
		const refused = rangeRefusal(e);
		if (refused) return { runs: empty, filter: Object.fromEntries(url.searchParams), range: { ...range, errors: refused } };
		return onSessionEnd(e);
	}
};
