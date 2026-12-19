import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { StaffRef } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export type AuditRow = { sequence: number; occurredAt: string; actor: StaffRef; actorRole?: string | null; action: string; targetType?: string | null; targetId?: string | null; outcome: string; reason?: string | null };

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireConfiguration(locals);
	const [head, verify] = await Promise.all([
		api.call<Record<string, unknown>>(cookies, countryPath('/audit/head')).catch(onSessionEnd),
		api.call<Record<string, unknown>>(cookies, countryPath('/audit/verify')).catch(onSessionEnd)
	]);
	// OP items 1, 8: the entries of a date range (last 30 days by default), actors by name.
	const pageNumber = Math.max(1, Number(url.searchParams.get('page')) || 1);
	const action = url.searchParams.get('action') ?? '';
	const { range, valid, from, to } = await listRange(url);
	const empty = { head, verify, entries: [] as AuditRow[], total: 0, range, action, pageNumber };
	if (!valid) return empty;
	const query = new URLSearchParams({ from, to, page: String(pageNumber), size: '50' });
	if (action) query.set('action', action);
	try {
		const { items, total } = await api.paged<AuditRow>(cookies, countryPath(`/audit/entries?${query}`));
		return { ...empty, entries: items, total };
	} catch (e) {
		const refused = rangeRefusal(e);
		if (refused) return { ...empty, range: { ...range, errors: refused } };
		return onSessionEnd(e);
	}
};
