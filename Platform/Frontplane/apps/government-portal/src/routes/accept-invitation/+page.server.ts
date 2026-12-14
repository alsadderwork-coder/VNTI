import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import type { Actions } from './$types';

export const actions: Actions = {
	default: async ({ request }) => {
		const form = await request.formData();
		const email = String(form.get('email') ?? '').trim();
		const password = String(form.get('password') ?? '');
		if (password !== String(form.get('confirm') ?? '')) return fail(400, { email, error: 'The passwords do not match.' });
		const result = await api.anonymous<{ error?: string; detail?: string }>('/auth/v1/accept-invitation', {
			method: 'POST',
			body: JSON.stringify({ email, code: String(form.get('code') ?? '').trim(), password })
		});
		if (!result.ok) return fail(result.status, { email, error: result.status === 429 ? 'Too many attempts. Wait a minute.' : (result.body?.error ?? result.body?.detail ?? 'The invitation could not be accepted.') });
		redirect(303, '/login?accepted=1');
	}
};
