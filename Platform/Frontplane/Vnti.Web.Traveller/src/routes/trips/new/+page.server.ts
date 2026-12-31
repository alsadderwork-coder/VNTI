import { fail, redirect } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { entryRightCheckout } from '#lib/server/checkout.js';
import { captureUrlTo } from '#lib/server/capture.js';
import { i18n } from '#lib/i18n.js';
import { leaveTo } from '#lib/server/leave.js';
import type { TripClearanceOption, TripView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

// ADR-041, ADR-063 (walkthrough item 14): "Get clearance" for a trip under a granted pre-clearance, on its own page (ADR-098). The destination
// answers with its pre-travel check. No mailbox access.
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	// Ahmad 22 December 2026: the trip's identity re-check runs on the provider's hosted capture page, which comes back
	// here with ?capture=<reference> (and the authorisation the traveller chose); the reference goes with the trip.
	const capture = url.searchParams.get('capture')?.trim() || null;
	const chosenDraft = url.searchParams.get('draft');
	const identity = { capture, chosenDraft, captureEnabled: captureUrlTo(`${url.origin}/trips/new`) !== null };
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

export const actions: Actions = {
	add: async ({ locals, cookies, request, url }) => {
		requireAccount(locals, url);
		const { t } = i18n(locals.locale);
		const data = await request.formData();
		const stay = Number(text(data, 'stayDays'));
		let trip: TripView;
		try {
			trip = await api.call<TripView>(cookies, '/api/traveller/trips', {
				method: 'POST',
				body: JSON.stringify({
					draftId: text(data, 'draftId'),
					mode: text(data, 'mode'),
					serviceNumber: text(data, 'serviceNumber'),
					arrivalDate: text(data, 'arrivalDate'),
					bookingReference: text(data, 'bookingReference'),
					departureDate: text(data, 'departureDate'),
					purpose: text(data, 'purpose'),
					stayDays: Number.isInteger(stay) && stay > 0 ? stay : null,
					faceToken: text(data, 'faceToken'),
					entryType: text(data, 'entryType'),
					passportConfirmed: data.get('passportConfirmed') === 'on'
				})
			});
		} catch (error) {
			const code = error instanceof ApiError ? error.code : undefined;
			const said = code === 'passport-changed' ? t('trips.passport.replaced') : code === 'passportConfirmed' ? t('trips.passport.confirmFirst') : message(error);
			return fail(400, { error: said, newSelfie: error instanceof ApiError && error.code === 'faceToken' });
		}
		// ADR-087: the identity check passed. A trip that needs an entry right first goes on to the destination's payment page.
		if (trip.status !== 'waitingEntryRight') redirect(303, '/trips?done=trips.added');
		const checkout = await entryRightCheckout(cookies, trip.id);
		if (checkout) return { checkout };
		// The country is slow to open it: the list goes there once it is ready.
		redirect(303, `/trips?done=trips.addedWaiting&pay=${encodeURIComponent(trip.id)}`);
	},
	// ADR-087: the trip's details are filled in (kept by the page), now the provider's hosted capture page; it comes back to this page for the same authorisation.
	identity: async ({ locals, request, url }) => {
		requireAccount(locals, url);
		const draftId = text(await request.formData(), 'draftId') ?? '';
		const target = captureUrlTo(`${url.origin}/trips/new?draft=${encodeURIComponent(draftId)}`);
		if (!target) return fail(400, { error: 'The identity provider is not configured.' });
		leaveTo(target);
	}
};
