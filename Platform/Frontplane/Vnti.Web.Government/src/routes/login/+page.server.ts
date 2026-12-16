import { fail, redirect } from '@sveltejs/kit';
import { loadTestUsers } from '@vnti/bff';
import type { TokenResponse } from '@vnti/bff';
import { api, country } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

// Local development only (see loadTestUsers): the seeded staff accounts of this country.
export const load: PageServerLoad = async () => ({ testUsers: await loadTestUsers(process.env) });

export const actions: Actions = {
	default: async ({ request, cookies, locals, getClientAddress }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const email = String(form.get('email') ?? '');
		const result = await api.anonymous<TokenResponse & { error?: string }>('/auth/v1/login', {
			method: 'POST',
			body: JSON.stringify({ email, password: form.get('password') })
		}, getClientAddress());
		if (!result.ok) return fail(result.status, { email, error: result.status === 429 ? t('common.tooMany') : (result.body?.error ?? t('login.failed')) });
		const accountCountry = result.body.account?.countryCode?.toUpperCase();
		if (accountCountry && accountCountry !== country) return fail(403, { email, error: t('login.otherCountry', { country: accountCountry }) });
		api.store(cookies, result.body);
		redirect(303, '/');
	}
};
