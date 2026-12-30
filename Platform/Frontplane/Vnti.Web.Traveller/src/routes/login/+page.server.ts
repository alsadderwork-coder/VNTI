import { fail, redirect } from '@sveltejs/kit';
import { loadTestUsers, type TokenResponse } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import { safeNext } from '#lib/server/guard.js';
import type { Actions, PageServerLoad } from './$types';

// Test users: local development only (see loadTestUsers); the seeded synthetic travellers.
export const load: PageServerLoad = async ({ url }) => ({
	verified: url.searchParams.has('verified'),
	reset: url.searchParams.has('reset'),
	email: url.searchParams.get('email') ?? '',
	next: safeNext(url.searchParams.get('next')),
	testUsers: await loadTestUsers(process.env)
});

export const actions: Actions = {
	default: async ({ request, cookies, locals, getClientAddress, url }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const email = String(form.get('email') ?? '').trim();
		const remember = form.get('remember') === 'on';
		const result = await api.anonymous<TokenResponse & { error?: string; code?: string; retryAt?: string | null }>('/auth/v1/login', {
			method: 'POST',
			body: JSON.stringify({ email, password: form.get('password'), remember })
		}, getClientAddress());
		// Said only after the right password (BR-AUTH-03): the address still waits for its code.
		if (!result.ok && result.body?.code === 'email-not-verified') redirect(303, `/verify-email?email=${encodeURIComponent(email)}`);
		if (!result.ok) {
			// ADR-096: the reason is said. A locked account says for how long, not until when: the server does not know the browser's clock.
			const code = result.body?.code ?? null;
			const minutes = Math.max(1, Math.ceil((Date.parse(result.body?.retryAt ?? '') - Date.now()) / 60_000) || 1);
			const error = result.status === 429 ? t('login.tooMany') : code === 'wrong-password' ? t('login.wrongPassword') : code === 'locked' ? t('login.locked', { minutes }) : t('login.failed');
			return fail(result.status, { email, remember, code, error });
		}
		api.store(cookies, result.body, remember);
		redirect(303, safeNext(url.searchParams.get('next')) ?? '/applications');
	}
};
