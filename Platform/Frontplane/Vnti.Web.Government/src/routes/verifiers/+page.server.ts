import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { VerifierView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireConfiguration(locals);
	return { verifiers: await api.call<VerifierView[]>(cookies, countryPath('/verifiers')).catch(onSessionEnd) };
};

export const actions: Actions = {
	register: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		let publicJwk: unknown;
		try {
			publicJwk = JSON.parse(String(form.get('publicJwk') ?? ''));
		} catch {
			return fail(400, { error: i18n(locals.locale).t('ver.done.invalidJwk') });
		}
		try {
			await api.call(cookies, countryPath('/verifiers'), {
				method: 'POST',
				body: JSON.stringify({
					clientId: String(form.get('clientId') ?? '').trim(),
					name: String(form.get('name') ?? '').trim(),
					claimSet: form.get('claimSet'),
					publicJwk
				})
			});
			return { done: i18n(locals.locale).t('ver.done.registered') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
