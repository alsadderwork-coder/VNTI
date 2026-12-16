import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { PageServerLoad } from './$types';

export type RunSummary = { id: string; applicationId: string; applicationNumber: string; productCode: string; productVersion: number; status: string; currentStepId: string; startedAt: string; updatedAt: string };

/** ADR-038 C10: runs of this node, paged and filtered, without personal data. */
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requirePermission(locals, P.applicationsRead);
	const query = new URLSearchParams();
	for (const key of ['product', 'status', 'step', 'from', 'to', 'page']) {
		const value = url.searchParams.get(key);
		if (value) query.set(key, key === 'from' || key === 'to' ? new Date(value).toISOString() : value);
	}
	query.set('size', '25');
	const runs = await api.call<{ items: RunSummary[]; total: number; page: number; size: number }>(cookies, countryPath(`/workflow/runs?${query}`)).catch(onSessionEnd);
	return { runs, filter: Object.fromEntries(url.searchParams) };
};
