import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireSupervisor } from '#lib/server/supervisor.js';
import type { AuthorisationView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireSupervisor(locals);
	return { authorisations: await api.call<AuthorisationView[]>(cookies, countryPath('/authorisations')).catch(onSessionEnd) };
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
