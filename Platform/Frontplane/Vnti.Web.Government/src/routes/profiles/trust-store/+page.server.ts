import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { TrustAnchor } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/** PEM or base64 DER to base64 DER, as the home service takes it. */
const der = (text: string) => text.split('\n').map((l) => l.trim()).filter((l) => l.length > 0 && !l.startsWith('-----')).join('');

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requireProfiles(locals, HP.trustStoreManage);
	const anchors = await homeApi.call<TrustAnchor[]>(cookies, '/api/platform/trust-anchors').catch(onProfileSessionEnd);
	return { anchors, self: account.id, selfName: account.displayName, selfEmail: account.email };
};

export const actions: Actions = {
	import: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStoreManage);
		const f = await request.formData();
		const body = { issuingCountry: String(f.get('issuingCountry') ?? '').trim().toUpperCase(), certificate: der(String(f.get('certificate') ?? '')), source: String(f.get('source') ?? '').trim() };
		return homePost(cookies, '/api/platform/trust-anchors', body, i18n(locals.locale).t('trust.done.imported'));
	},
	approve: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStoreManage);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/trust-anchors/${f.get('id')}/approve`, {}, i18n(locals.locale).t('trust.done.approved'));
	},
	withdraw: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStoreManage);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/trust-anchors/${f.get('id')}/withdraw`, { reason: String(f.get('reason') ?? '').trim() }, i18n(locals.locale).t('trust.done.withdrawn'));
	},
	crl: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.trustStoreManage);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/trust-anchors/${f.get('id')}/crl`, { crl: der(String(f.get('crl') ?? '')) }, i18n(locals.locale).t('trust.done.crl'));
	}
};
