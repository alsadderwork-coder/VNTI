import { fail } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { DraftView, TripView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

// ADR-041: trips the traveller declares; the destination answers with its pre-travel check. No mailbox access.
export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireAccount(locals);
	try {
		const [trips, applications] = await Promise.all([
			api.call<TripView[]>(cookies, '/api/traveller/trips'),
			api.call<DraftView[]>(cookies, '/api/traveller/applications')
		]);
		return { trips, granted: applications.filter((a) => a.status === 'Granted') };
	} catch (error) {
		if (error instanceof ApiError && error.status === 409) return { trips: [], granted: [] };
		return onSessionEnd(error);
	}
};

const text = (data: FormData, name: string) => {
	const value = String(data.get(name) ?? '').trim();
	return value.length ? value : null;
};

export const actions: Actions = {
	add: async ({ locals, cookies, request }) => {
		requireAccount(locals);
		const data = await request.formData();
		try {
			await api.call(cookies, '/api/traveller/trips', {
				method: 'POST',
				body: JSON.stringify({
					draftId: text(data, 'draftId'),
					mode: text(data, 'mode'),
					carrier: text(data, 'carrier'),
					serviceNumber: text(data, 'serviceNumber'),
					arrivalDate: text(data, 'arrivalDate'),
					bookingReference: text(data, 'bookingReference')
				})
			});
			return { added: true };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	remove: async ({ locals, cookies, request }) => {
		requireAccount(locals);
		const id = String((await request.formData()).get('id') ?? '');
		try {
			await api.call(cookies, `/api/traveller/trips/${encodeURIComponent(id)}`, { method: 'DELETE' });
			return { removed: true };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
