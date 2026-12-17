import { fail, redirect } from '@sveltejs/kit';
import { loadTestUsers } from '@vnti/bff';
import type { TokenResponse } from '@vnti/bff';
import { api, country, homeApi } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

// Local development only (see loadTestUsers): the seeded staff accounts of this country.
export const load: PageServerLoad = async () => ({ testUsers: await loadTestUsers(process.env) });

type SignIn = { ok: boolean; status: number; body: TokenResponse & { error?: string } };

export const actions: Actions = {
	default: async ({ request, cookies, locals, getClientAddress }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const email = String(form.get('email') ?? '');
		const body = JSON.stringify({ email, password: form.get('password') });
		const client = getClientAddress();
		// ADR-052: one sign-in screen, two services. Case work staff hold a node account; citizen profile staff hold
		// an account on the country's home service. Each service checks its own credentials and permissions.
		const [node, home] = (await Promise.all([
			api.anonymous<TokenResponse & { error?: string }>('/auth/v1/login', { method: 'POST', body }, client),
			homeApi.anonymous<TokenResponse & { error?: string }>('/auth/v1/platform/login', { method: 'POST', body }, client).catch(() => null)
		])) as [SignIn, SignIn | null];
		const nodeCountry = node.ok ? node.body.account?.countryCode?.toUpperCase() : undefined;
		if (node.ok && nodeCountry && nodeCountry !== country) return fail(403, { email, error: t('login.otherCountry', { country: nodeCountry }) });
		if (!node.ok && !home?.ok) {
			const tooMany = node.status === 429 || home?.status === 429;
			return fail(node.status, { email, error: tooMany ? t('common.tooMany') : (node.body?.error ?? t('login.failed')) });
		}
		api.clear(cookies);
		homeApi.clear(cookies);
		if (node.ok) api.store(cookies, node.body);
		if (home?.ok) homeApi.store(cookies, home.body);
		redirect(303, '/');
	}
};
