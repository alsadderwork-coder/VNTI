import { fail } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { TripClearanceOption, TripView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

// ADR-041, ADR-063 (walkthrough item 14): the traveller's trips with the destination's pre-travel answer. No mailbox access.
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	try {
		const [trips, options] = await Promise.all([
			api.call<TripView[]>(cookies, '/api/traveller/trips'),
			api.call<TripClearanceOption[]>(cookies, '/api/traveller/trips/options')
		]);
		return { trips, options };
	} catch (error) {
		if (error instanceof ApiError && error.status === 409) return { trips: [] as TripView[], options: [] as TripClearanceOption[] };
		return onSessionEnd(error);
	}
};

export const actions: Actions = {
	remove: async ({ locals, cookies, request, url }) => {
		requireAccount(locals, url);
		const id = String((await request.formData()).get('id') ?? '');
		try {
			await api.call(cookies, `/api/traveller/trips/${encodeURIComponent(id)}`, { method: 'DELETE' });
			return { removed: true };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
