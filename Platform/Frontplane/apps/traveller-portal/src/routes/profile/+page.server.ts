import { fail } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { ProfileView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireAccount(locals);
	const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd);
	return { profile };
};

export const actions: Actions = {
	personal: async ({ request, cookies }) => {
		const form = await request.formData();
		const details = {
			givenNames: String(form.get('givenNames') ?? '').trim(),
			surname: String(form.get('surname') ?? '').trim(),
			dateOfBirth: String(form.get('dateOfBirth') ?? ''),
			nationality: String(form.get('nationality') ?? '').trim().toUpperCase()
		};
		try {
			await api.call(cookies, '/api/traveller/profile/personal', { method: 'PUT', body: JSON.stringify(details) });
			return { section: 'personal', saved: true };
		} catch (error) {
			return fail(400, { section: 'personal', error: message(error) });
		}
	},
	document: async ({ request, cookies }) => {
		const form = await request.formData();
		const input = {
			documentType: 'Passport',
			issuingCountry: String(form.get('issuingCountry') ?? '').trim().toUpperCase(),
			number: String(form.get('number') ?? '').trim().toUpperCase(),
			expiresOn: String(form.get('expiresOn') ?? '')
		};
		try {
			await api.call(cookies, '/api/traveller/profile/documents', { method: 'POST', body: JSON.stringify(input) });
			return { section: 'document', saved: true };
		} catch (error) {
			return fail(400, { section: 'document', error: message(error) });
		}
	},
	identity: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, '/api/traveller/profile/verify-identity', {
				method: 'POST',
				body: JSON.stringify({ faceToken: String(form.get('faceToken') ?? '').trim() })
			});
			return { section: 'identity', saved: true };
		} catch (error) {
			return fail(400, { section: 'identity', error: message(error) });
		}
	}
};
