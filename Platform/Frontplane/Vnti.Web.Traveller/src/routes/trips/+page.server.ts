import { fail } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { entryRightCheckout } from '#lib/server/checkout.js';
import { captureUrlTo } from '#lib/server/capture.js';
import { leaveTo } from '#lib/server/leave.js';
import type { TripClearanceOption, TripView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

// ADR-041, ADR-063 (walkthrough item 14): "Get clearance" for a trip under a granted pre-clearance. The destination
// answers with its pre-travel check. No mailbox access.
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	// Ahmad 22 December 2026: the trip's identity re-check runs on the provider's hosted capture page, which comes back
	// here with ?capture=<reference> (and the authorisation the traveller chose); the reference goes with the trip.
	const capture = url.searchParams.get('capture')?.trim() || null;
	const chosenDraft = url.searchParams.get('draft');
	const identity = { capture, chosenDraft, captureReturn: `${url.origin}/trips`, captureEnabled: captureUrlTo(`${url.origin}/trips`) !== null };
	try {
		const [trips, options] = await Promise.all([
			api.call<TripView[]>(cookies, '/api/traveller/trips'),
			api.call<TripClearanceOption[]>(cookies, '/api/traveller/trips/options')
		]);
		return { trips, options, ...identity };
	} catch (error) {
		if (error instanceof ApiError && error.status === 409) return { trips: [] as TripView[], options: [] as TripClearanceOption[], ...identity };
		return onSessionEnd(error);
	}
};

const text = (data: FormData, name: string) => {
	const value = String(data.get(name) ?? '').trim();
	return value.length ? value : null;
};

/** The departure the traveller typed in their own time zone (datetime-local), as an instant. */
function departureAt(data: FormData): string | null {
	const local = text(data, 'departureAt');
	const offset = Number(text(data, 'tzOffset') ?? '0');
	if (!local || !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(local) || !Number.isFinite(offset)) return null;
	const utc = Date.parse(`${local}:00Z`) + offset * 60_000;
	return Number.isNaN(utc) ? null : new Date(utc).toISOString();
}

export const actions: Actions = {
	add: async ({ locals, cookies, request, url }) => {
		requireAccount(locals, url);
		const data = await request.formData();
		const stay = Number(text(data, 'stayDays'));
		try {
			await api.call(cookies, '/api/traveller/trips', {
				method: 'POST',
				body: JSON.stringify({
					draftId: text(data, 'draftId'),
					mode: text(data, 'mode'),
					carrier: text(data, 'carrier'),
					serviceNumber: text(data, 'serviceNumber'),
					arrivalDate: text(data, 'arrivalDate'),
					bookingReference: text(data, 'bookingReference'),
					departureAt: departureAt(data),
					purpose: text(data, 'purpose'),
					stayDays: Number.isInteger(stay) && stay > 0 ? stay : null,
					faceToken: text(data, 'faceToken')
				})
			});
			return { added: true };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	// Ahmad 22 December 2026: go to the provider's hosted capture page; it comes back to this page for the same authorisation.
	identity: async ({ locals, request, url }) => {
		requireAccount(locals, url);
		const draftId = text(await request.formData(), 'draftId') ?? '';
		const target = captureUrlTo(`${url.origin}/trips?draft=${encodeURIComponent(draftId)}`);
		if (!target) return fail(400, { error: 'The identity provider is not configured.' });
		leaveTo(target);
	},
	// ADR-074: ask the destination for an entry right of one type; it answers with a payment link (or issues a free one).
	entryRight: async ({ locals, cookies, request, url }) => {
		requireAccount(locals, url);
		const data = await request.formData();
		const draftId = text(data, 'draftId') ?? '';
		const typeCode = text(data, 'typeCode') ?? '';
		try {
			await api.call(cookies, '/api/traveller/entry-rights', { method: 'POST', body: JSON.stringify({ draftId, typeCode }) });
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		// Straight to the destination's payment page, as with a real provider; it returns to Trips.
		const checkout = await entryRightCheckout(cookies, draftId, typeCode);
		if (checkout) leaveTo(checkout);
		return { entryRequested: true };
	},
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
