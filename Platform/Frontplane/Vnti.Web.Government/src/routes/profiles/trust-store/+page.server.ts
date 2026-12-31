import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { TrustAnchor } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/** PEM or base64 DER to base64 DER, as the home service takes it. */
const der = (text: string) => text.split('\n').map((l) => l.trim()).filter((l) => l.length > 0 && !l.startsWith('-----')).join('');

const imported = (f: FormData) => ({ issuingCountry: String(f.get('issuingCountry') ?? '').trim().toUpperCase(), certificate: der(String(f.get('certificate') ?? '')), source: String(f.get('source') ?? '').trim() });

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireProfiles(locals, HP.trustStore);
	const anchors = await homeApi.call<TrustAnchor[]>(cookies, '/api/platform/trust-anchors').catch(onProfileSessionEnd);
	return { anchors };
};

export const actions: Actions = {
	// ADR-097: one person is enough, so the page first shows what the certificate says; only then is it put in use.
	check: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStore);
		const body = imported(await request.formData());
		try {
			return { checked: await homeApi.call<TrustAnchor>(cookies, '/api/platform/trust-anchors/check', { method: 'POST', body: JSON.stringify(body) }), certificate: body.certificate };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	import: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStore);
		const body = imported(await request.formData());
		return homePost(cookies, '/api/platform/trust-anchors', body, i18n(locals.locale).t('trust.done.imported'));
	},
	approve: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStore);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/trust-anchors/${f.get('id')}/approve`, {}, i18n(locals.locale).t('trust.done.approved'));
	},
	withdraw: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStore);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/trust-anchors/${f.get('id')}/withdraw`, { reason: String(f.get('reason') ?? '').trim() }, i18n(locals.locale).t('trust.done.withdrawn'));
	},
	crl: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStore);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/trust-anchors/${f.get('id')}/crl`, { crl: der(String(f.get('crl') ?? '')) }, i18n(locals.locale).t('trust.done.crl'));
	}
};
