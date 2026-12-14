import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { VerifierView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireConfiguration(locals);
	return { verifiers: await api.call<VerifierView[]>(cookies, countryPath('/verifiers')).catch(onSessionEnd) };
};

export const actions: Actions = {
	register: async ({ request, cookies }) => {
		const form = await request.formData();
		let publicJwk: unknown;
		try {
			publicJwk = JSON.parse(String(form.get('publicJwk') ?? ''));
		} catch {
			return fail(400, { error: 'The public key is not valid JSON (JWK).' });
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
			return { done: 'Verifier registered.' };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
