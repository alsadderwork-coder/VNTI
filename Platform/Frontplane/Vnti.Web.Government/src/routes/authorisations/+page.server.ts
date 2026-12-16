import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireSupervisor } from '#lib/server/supervisor.js';
import type { AuthorisationView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireSupervisor(locals);
	const pageNumber = Math.max(1, Number(url.searchParams.get('page')) || 1);
	const size = 50;
	const { items, total } = await api.paged<AuthorisationView>(cookies, countryPath(`/authorisations?page=${pageNumber}&size=${size}`)).catch(onSessionEnd);
	return { authorisations: items, paging: { page: pageNumber, size, total } };
};

export const actions: Actions = {
	status: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/authorisations/${form.get('id')}/status`), {
				method: 'POST',
				body: JSON.stringify({ status: form.get('status'), reason: String(form.get('reason') ?? '').trim() })
			});
			return { done: i18n(locals.locale).t('auth.done', { number: String(form.get('number')), status: i18n(locals.locale).status(String(form.get('status'))) }) };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
