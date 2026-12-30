import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { approvalActions, approvalReasons } from '#lib/server/approval.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import { P, permissionsOf } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { TripPage } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/** ADR-093: one trip on its own page: what decides it, without the rest of the traveller's file. */
export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requireCaseworker(locals);
	const trip = await api.call<TripPage>(cookies, countryPath(`/trip-clearances/${params.id}`)).catch(onSessionEnd);
	return { page: trip, supervisor: permissionsOf(account).has(P.applicationsSupervise), reasons: trip.approvalActions ? await approvalReasons({ cookies }) : [] };
};

export const actions: Actions = {
	...approvalActions,
	claim: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/applications/${String(form.get('applicationId') ?? '')}/claim`), { method: 'POST', body: '{}' });
			return { done: i18n(locals.locale).t('case.done.claimed') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	// ADR-063, ADR-093: clear the trip, or tell the traveller to act; the reason stays with this country.
	decide: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		const clear = form.get('clear') === 'true';
		try {
			await api.call(cookies, countryPath(`/applications/${String(form.get('applicationId') ?? '')}/trips/${params.id}/decision`), {
				method: 'POST',
				body: JSON.stringify({ clear, note: String(form.get('note') ?? '').trim() || null })
			});
			return { done: i18n(locals.locale).t(clear ? 'case.trips.done.cleared' : 'case.trips.done.actionNeeded') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
