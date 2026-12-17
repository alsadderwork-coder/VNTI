import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { CatalogueItem, CountryProfile, FirstApprovalPreview, ProfileView, TravellerAttachment } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireAccount(locals);
	const [catalogue, profile, countries, uploads, firstApproval] = await Promise.all([
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd),
		api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : [])),
		// ADR-040: documents uploaded for a service and not yet sent.
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments').catch(() => [] as TravellerAttachment[]),
		// ADR-049: the home country approves first, or the traveller picks a primary country.
		api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null)
	]);
	// ADR-028: a lanes-only country takes no visa applications; ADR-033 R4: it may offer a lane enrolment product.
	const lanesOnly = countries.filter((c) => c.participation === 'lanesOnly');
	const closed = new Set(lanesOnly.map((c) => c.country));
	// ADR-033 R1: the travel documents the traveller holds, to offer a choice where a product accepts more than one.
	const heldDocuments = [...new Set(profile.documents.filter((d) => d.status === 'Active').map((d) => d.documentType))];
	return {
		catalogue: catalogue.filter((c) => !closed.has(c.destination) || c.publication.kind === 'laneEnrolment'),
		lanesOnly,
		heldDocuments,
		profileStatus: profile.status,
		nationality: profile.personal?.nationality ?? null,
		uploads,
		firstApproval,
		countries
	};
};

const key = (item: CatalogueItem) => `${item.destination}:${item.productCode}`;

export const actions: Actions = {
	default: async ({ request, cookies, locals }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const catalogue = await api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : []));
		const selected = new Set(form.getAll('product').map(String));
		const items = catalogue
			.filter((item) => selected.has(key(item)))
			.map((item) => ({
				destination: item.destination,
				productCode: item.productCode,
				expedited: form.get(`${key(item)}:expedite`) === 'on',
				priority: form.get(`${key(item)}:priority`) === 'on',
				travelDocument: String(form.get(`${key(item)}:travelDocument`) ?? 'P'),
				answers: Object.fromEntries(item.publication.questions.map((q) => [q.id, String(form.get(`${key(item)}:${q.id}`) ?? '').trim()])),
				primary: form.get('primary') === key(item)
			}));
		// ADR-049: the questions of the home country's approval, when it asks any.
		const homeAnswers = Object.fromEntries([...form.entries()].filter(([k]) => k.startsWith('home:')).map(([k, v]) => [k.slice(5), String(v).trim()]));
		if (items.length === 0) return fail(400, { error: t('apply.chooseOne') });
		if (form.get('consent') !== 'on') return fail(400, { error: t('apply.consentRequired') });
		try {
			await api.call(cookies, '/api/traveller/submissions', { method: 'POST', body: JSON.stringify({ items, consentGiven: true, homeAnswers }) });
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, '/applications?submitted=1');
	}
};
