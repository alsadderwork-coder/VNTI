import { fail, redirect } from '@sveltejs/kit';
import type { TokenResponse } from '@vnti/bff';
import { api, country } from '#lib/server/api.js';
import type { Actions } from './$types';

export const actions: Actions = {
	default: async ({ request, cookies }) => {
		const form = await request.formData();
		const email = String(form.get('email') ?? '');
		const result = await api.anonymous<TokenResponse & { error?: string }>('/auth/v1/login', {
			method: 'POST',
			body: JSON.stringify({ email, password: form.get('password') })
		});
		if (!result.ok) return fail(result.status, { email, error: result.status === 429 ? 'Too many attempts. Wait a minute.' : (result.body?.error ?? 'Sign-in failed.') });
		const accountCountry = result.body.account?.countryCode?.toUpperCase();
		if (accountCountry && accountCountry !== country) return fail(403, { email, error: `This account belongs to destination ${accountCountry}.` });
		api.store(cookies, result.body);
		redirect(303, '/applications');
	}
};
