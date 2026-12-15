import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import type { Actions } from './$types';

export const actions: Actions = {
	default: async ({ request, locals }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const email = String(form.get('email') ?? '').trim();
		const password = String(form.get('password') ?? '');
		if (password !== String(form.get('confirm') ?? '')) return fail(400, { email, error: t('invite.mismatch') });
		const result = await api.anonymous<{ error?: string; detail?: string }>('/auth/v1/accept-invitation', {
			method: 'POST',
			body: JSON.stringify({ email, code: String(form.get('code') ?? '').trim(), password })
		});
		if (!result.ok) return fail(result.status, { email, error: result.status === 429 ? t('common.tooMany') : (result.body?.error ?? result.body?.detail ?? t('invite.failed')) });
		redirect(303, '/login?accepted=1');
	}
};
