import { fail } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { CombinedCard } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

// ADR-028: one view of every valid authorisation. Each one stays signed by its own destination.
// ADR-035: the home service's card (number, validity, printed card orders) is part of the same view.
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	try {
		return { card: await api.call<CombinedCard>(cookies, '/api/traveller/card') };
	} catch (error) {
		// 409: the profile is not complete yet, so there is nothing to show.
		if (error instanceof ApiError && error.status === 409) return { card: null };
		return onSessionEnd(error);
	}
};

export const actions: Actions = {
	reprint: async ({ locals, cookies, url }) => {
		requireAccount(locals, url);
		try {
			await api.call(cookies, '/api/traveller/card/reprint', { method: 'POST' });
			return { reprinted: true };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
