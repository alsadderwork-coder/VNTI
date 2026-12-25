import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { rememberQueue } from '#lib/server/queue.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import { P, can } from '#lib/permissions.js';
import type { CaseSummary } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

const passThrough = ['status', 'view', 'number', 'passport', 'name', 'nationality', 'risk', 'overdue', 'expedited', 'sort', 'dir'];

/** OP items 1-5: date range, exact search, filters, quick views and server-side sorting, all in the page address. */
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireCaseworker(locals);
	rememberQueue(cookies, url);
	const pageNumber = Math.max(1, Number(url.searchParams.get('page')) || 1);
	const size = 50;
	const filters = Object.fromEntries(passThrough.map((k) => [k, url.searchParams.get(k) ?? '']));
	const { range, valid, from, to } = await listRange(url);
	// The button shows only while there is a case to take; without an answer it stays, and says so when nothing waits.
	const claimable = can(locals.account, P.applicationsDecide) && (await api.call<{ available: boolean }>(cookies, countryPath('/applications/claim-next')).then((r) => r.available).catch(() => true));
	const empty = { claimable, cases: [] as CaseSummary[], filters, range, paging: { page: pageNumber, size, total: 0 } };
	if (!valid) return empty;
	const query = new URLSearchParams({ page: String(pageNumber), size: String(size), from, to });
	for (const k of passThrough) if (filters[k]) query.set(k, filters[k]);
	try {
		const { items: cases, total } = await api.paged<CaseSummary>(cookies, countryPath(`/applications?${query}`));
		return { claimable, cases, filters, range, paging: { page: pageNumber, size, total } };
	} catch (e) {
		const refused = rangeRefusal(e);
		if (refused) return { ...empty, range: { ...range, errors: refused } };
		return onSessionEnd(e);
	}
};

export const actions: Actions = {
	// OP item 3: the top case in queue order goes to the officer; no picking.
	claimNext: async ({ cookies, locals }) => {
		requireCaseworker(locals);
		let id: string | null = null;
		try {
			const result = await api.call<{ applicationId: string } | null>(cookies, countryPath('/applications/claim-next'), { method: 'POST' });
			id = result?.applicationId ?? null;
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		if (!id) return fail(404, { nothing: true });
		redirect(303, `/applications/${id}`);
	}
};
