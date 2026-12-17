import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = () => ({ homeCountry: process.env.HOME_COUNTRY ?? '' });

export const actions: Actions = {
	default: async ({ request, locals, getClientAddress }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const email = String(form.get('email') ?? '');
		const result = await api.anonymous<{ detail?: string }>('/auth/v1/register', {
			method: 'POST',
			body: JSON.stringify({ email, password: form.get('password'), displayName: form.get('displayName'), language: locals.locale })
		}, getClientAddress());
		if (!result.ok) return fail(result.status, { email, error: result.body?.detail ?? t('register.failed') });
		redirect(303, `/verify-email?email=${encodeURIComponent(email)}`);
	}
};
