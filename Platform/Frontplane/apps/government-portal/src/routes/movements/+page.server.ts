import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireSupervisor, requireCaseworker } from '#lib/server/supervisor.js';
import type { MovementDiscrepancy, MovementHistory } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

const statuses = ['Open', 'Dismissed', 'Established'];

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireCaseworker(locals);
	const status = statuses.includes(url.searchParams.get('status') ?? '') ? url.searchParams.get('status')! : 'Open';
	const number = (url.searchParams.get('authorisation') ?? '').trim();
	const discrepancies = await api.call<MovementDiscrepancy[]>(cookies, countryPath(`/movement/discrepancies?status=${status}`)).catch(onSessionEnd);
	let history: MovementHistory | null = null;
	let historyError: string | null = null;
	if (number) {
		try {
			history = await api.call<MovementHistory>(cookies, countryPath(`/movement/authorisations/${encodeURIComponent(number)}`));
		} catch (error) {
			historyError = message(error);
		}
	}
	return { status, number, discrepancies, history, historyError };
};

export const actions: Actions = {
	review: async ({ request, cookies, locals }) => {
		requireSupervisor(locals);
		const form = await request.formData();
		try {
			const result = await api.call<MovementDiscrepancy>(cookies, countryPath(`/movement/discrepancies/${form.get('id')}/review`), {
				method: 'POST',
				body: JSON.stringify({ establish: form.get('outcome') === 'establish', note: String(form.get('note') ?? '').trim() })
			});
			return { done: i18n(locals.locale).t('mov.done.reviewed', { number: result.authorisationNumber, status: i18n(locals.locale).status(result.status) }) };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	extend: async ({ request, cookies, locals }) => {
		requireSupervisor(locals);
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/authorisations/${form.get('id')}/stay-extension`), {
				method: 'POST',
				body: JSON.stringify({ days: Number(form.get('days')), reason: String(form.get('reason') ?? '').trim() })
			});
			return { done: i18n(locals.locale).t('mov.done.extended', { number: String(form.get('number')) }) };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
