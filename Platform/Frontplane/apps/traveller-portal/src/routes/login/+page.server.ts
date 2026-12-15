import { fail, redirect } from '@sveltejs/kit';
import type { TokenResponse } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import { safeNext } from '#lib/server/guard.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = ({ url }) => ({ verified: url.searchParams.has('verified'), email: url.searchParams.get('email') ?? '', next: safeNext(url.searchParams.get('next')) });

export const actions: Actions = {
	default: async ({ request, cookies, locals, getClientAddress, url }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const email = String(form.get('email') ?? '');
		const result = await api.anonymous<TokenResponse & { error?: string }>('/auth/v1/login', {
			method: 'POST',
			body: JSON.stringify({ email, password: form.get('password') })
		}, getClientAddress());
		if (!result.ok) return fail(result.status, { email, error: result.status === 429 ? t('login.tooMany') : t('login.failed') });
		api.store(cookies, result.body);
		redirect(303, safeNext(url.searchParams.get('next')) ?? '/applications');
	}
};
