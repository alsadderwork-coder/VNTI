import { error, redirect } from '@sveltejs/kit';
import { api, countryPath, homeApi } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { onProfileSessionEnd } from '#lib/server/profiles.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { P, HP, can } from '#lib/permissions.js';
import type { ArrivingTrip, OurTravellerTrip } from '#lib/types.js';
import type { PageServerLoad } from './$types';

const statuses = ['Checking', 'Clear', 'ActionNeeded', 'NoAnswerInTime', 'WaitingEntryRight', 'NeedsOfficer', 'PassportChanged', 'Cancelled'];

/**
 * OP item 16, ADR-093: trips by arrival day, today to one month ahead unless other days are chosen; the service puts the
 * ones an officer must decide first. "Coming to us" (this country as destination, its own trip checks only) and "Our travellers"
 * (this country as profile owner: its profile holders' requests to every destination, status only, audited at home).
 */
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	const account = locals.account;
	if (!account) redirect(303, '/login');
	const incoming = can(account, P.applicationsRead);
	const ours = can(account, HP.trips);
	if (!incoming && !ours) error(403, 'Not allowed');
	const tab = url.searchParams.get('tab') === 'ours' && ours ? 'ours' : incoming ? 'in' : 'ours';
	const status = statuses.includes(url.searchParams.get('status') ?? '') ? url.searchParams.get('status')! : '';
	const destination = (url.searchParams.get('destination') ?? '').trim().toUpperCase().slice(0, 2);
	const pageNumber = Math.max(1, Number(url.searchParams.get('page')) || 1);
	const size = 50;
	const { range, valid, from, to } = await listRange(url, true);
	const base = { tab, tabs: { incoming, ours }, status, destination, range, paging: { page: pageNumber, size, total: 0 }, arriving: [] as ArrivingTrip[], travellers: [] as OurTravellerTrip[] };
	if (!valid) return base;
	const query = new URLSearchParams({ page: String(pageNumber), size: String(size), from, to });
	if (status) query.set('status', status);
	try {
		if (tab === 'in') {
			const { items, total } = await api.paged<ArrivingTrip>(cookies, countryPath(`/trip-clearances?${query}`));
			return { ...base, arriving: items, paging: { ...base.paging, total } };
		}
		if (destination) query.set('destination', destination);
		const { items, total } = await homeApi.paged<OurTravellerTrip>(cookies, `/api/platform/trips?${query}`);
		return { ...base, travellers: items, paging: { ...base.paging, total } };
	} catch (e) {
		const refused = rangeRefusal(e);
		if (refused) return { ...base, range: { ...range, errors: refused } };
		return tab === 'in' ? onSessionEnd(e) : onProfileSessionEnd(e);
	}
};
