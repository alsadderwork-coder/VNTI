import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import type { Actions } from './$types';

// ADR-063 (walkthrough item 1): the answer is the same whether or not the address has an account.
export const actions: Actions = {
	default: async ({ request, locals }) => {
		const form = await request.formData();
		const email = String(form.get('email') ?? '').trim();
		const result = await api.anonymous('/auth/v1/forgot-password', { method: 'POST', body: JSON.stringify({ email }) });
		if (result.status === 429) return fail(429, { email, error: i18n(locals.locale).t('common.tooMany') });
		redirect(303, `/reset-password?sent=1&email=${encodeURIComponent(email)}`);
	}
};
