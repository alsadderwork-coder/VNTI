import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { rememberQueue } from '#lib/server/queue.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { mayDecide } from '#lib/permissions.js';
import type { CaseSummary } from '#lib/types.js';
import type { Cookies } from '@sveltejs/kit';
import { P } from '#lib/permissions.js';

export type CaseKind = 'citizens' | 'foreign';
const readOf = { citizens: P.citizensRead, foreign: P.applicationsRead };
/** Statuses the portal shows that are not a step of the case (ADR-092, ADR-094). */
const shown = ['Resubmitted', 'AwaitingSupervisor', 'Suspended', 'Revoked'];
const passThrough = ['status', 'view', 'number', 'passport', 'name', 'nationality', 'type', 'risk', 'overdue', 'expedited', 'sort', 'dir'];

type Event = { locals: App.Locals; cookies: Cookies; url: URL };

/**
 * OP items 1-5: date range, exact search, filters, quick views and server-side sorting, all in the page address. ADR-095:
 * one list for the country's own citizens and one for foreign applicants, each behind its own permission.
 */
export async function loadQueue(kind: CaseKind, { locals, cookies, url }: Event) {
	requirePermission(locals, readOf[kind]);
	rememberQueue(cookies, url);
	const pageNumber = Math.max(1, Number(url.searchParams.get('page')) || 1);
	const size = 50;
	const filters = Object.fromEntries(passThrough.map((k) => [k, url.searchParams.get(k) ?? '']));
	const { range, valid, from, to } = await listRange(url, false, filters.view === 'mine' || filters.view === 'unclaimed');
	// The button shows only while there is a case to take; without an answer it stays, and says so when nothing waits.
	const claimable = mayDecide(locals.account, kind) && (await api.call<{ available: boolean }>(cookies, countryPath(`/applications/claim-next?kind=${kind}`)).then((r) => r.available).catch(() => true));
	const empty = { kind, claimable, cases: [] as CaseSummary[], filters, range, paging: { page: pageNumber, size, total: 0 } };
	if (!valid) return empty;
	const query = new URLSearchParams({ page: String(pageNumber), size: String(size), kind, ...(from || to ? { from, to } : {}) });
	for (const k of passThrough) if (filters[k]) query.set(k === 'status' && shown.includes(filters[k]) ? 'shown' : k, filters[k]);
	try {
		const { items: cases, total } = await api.paged<CaseSummary>(cookies, countryPath(`/applications?${query}`));
		return { kind, claimable, cases, filters, range, paging: { page: pageNumber, size, total } };
	} catch (e) {
		const refused = rangeRefusal(e);
		if (refused) return { ...empty, range: { ...range, errors: refused } };
		return onSessionEnd(e);
	}
}

/** OP item 3: the top case in queue order goes to the officer; no picking. */
export async function claimNext(kind: CaseKind, { locals, cookies }: Omit<Event, 'url'>) {
	requirePermission(locals, readOf[kind]);
	let id: string | null = null;
	try {
		const result = await api.call<{ applicationId: string } | null>(cookies, countryPath(`/applications/claim-next?kind=${kind}`), { method: 'POST' });
		id = result?.applicationId ?? null;
	} catch (e) {
		return fail(400, { error: message(e) });
	}
	if (!id) return fail(404, { nothing: true });
	redirect(303, `/applications/${id}`);
}
