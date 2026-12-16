import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = ({ url }) => ({ email: url.searchParams.get('email') ?? '' });

export const actions: Actions = {
	verify: async ({ request, locals, getClientAddress }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const email = String(form.get('email') ?? '');
		const result = await api.anonymous('/auth/v1/verify-email', { method: 'POST', body: JSON.stringify({ email, code: form.get('code') }) }, getClientAddress());
		if (!result.ok) return fail(400, { email, error: t('verify.invalid') });
		redirect(303, `/login?verified=1&email=${encodeURIComponent(email)}`);
	},
	resend: async ({ request, getClientAddress }) => {
		const form = await request.formData();
		const email = String(form.get('email') ?? '');
		await api.anonymous('/auth/v1/resend-code', { method: 'POST', body: JSON.stringify({ email }) }, getClientAddress());
		return { email, resent: true };
	}
};
