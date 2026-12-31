import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { acceptedTerms, refusedToSend, termsVersion } from '#lib/server/shared-content.js';
import { applicationCheckout } from '#lib/server/checkout.js';
import { leaveTo } from '#lib/server/leave.js';
import type { CatalogueItem, CountryProfile, FirstApprovalPreview, ProfileView, SubmissionView, TravellerAttachment } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import { controlsOf } from '@vnti/ui/applicant-form.svelte';
import { addableServices, includedCountries } from '#lib/server/offer.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	const [catalogue, profile, countries, uploads, firstApproval, submissions, terms] = await Promise.all([
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd),
		api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : [])),
		// ADR-040: documents uploaded for a service and not yet sent.
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments').catch(() => [] as TravellerAttachment[]),
		// ADR-049: the home country approves first, or the traveller picks a primary country.
		api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null),
		api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(() => [] as SubmissionView[]),
		termsVersion()
	]);
	// ADR-051 decision 2 and 3: one application per traveller; while it is open, this page adds countries to it.
	const open = submissions.find((s) => s.open && s.subStatus !== 'Draft') ?? null;
	// ADR-063 (walkthrough item 18): a new application goes through the guided flow; this page adds countries to the open one.
	if (!open) redirect(303, '/application');
	const included = includedCountries(open);
	const offered = addableServices(catalogue, countries, firstApproval, open);
	// Every country is in the application already: nothing to add.
	if (catalogue.length > 0 && offered.length === 0) redirect(303, '/applications');
	const lanesOnly = countries.filter((c) => c.participation === 'lanesOnly');
	// ADR-033 R1: the travel documents the traveller holds, to offer a choice where a product accepts more than one.
	const heldDocuments = [...new Set(profile.documents.filter((d) => d.status === 'Active').map((d) => d.documentType))];
	return {
		catalogue: offered,
		termsVersion: terms,
		allCatalogue: catalogue,
		amend: open ? { id: open.id, firstApprover: open.firstApprover, included } : null,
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
				// ADR-059: the service's questions and the fields of the form shown for the traveller's nationality.
				answers: Object.fromEntries(
					[...item.publication.questions.map((q) => q.id), ...(item.publication.forms ?? []).flatMap((x) => controlsOf(x.layout).filter((c) => c.kind !== 'heading').map((c) => c.id))]
						.filter((id) => form.has(`${key(item)}:${id}`))
						.map((id) => [id, String(form.get(`${key(item)}:${id}`) ?? '').trim()])
				)
			}));
		// ADR-049: the questions of the home country's approval, when it asks any.
		const homeAnswers = Object.fromEntries([...form.entries()].filter(([k]) => k.startsWith('home:')).map(([k, v]) => [k.slice(5), String(v).trim()]));
		if (items.length === 0) return fail(400, { error: t('apply.chooseOne') });
		if (form.get('consent') !== 'on') return fail(400, { error: t('apply.consentRequired') });
		const amend = String(form.get('amend') ?? '');
		try {
			if (amend) await api.call(cookies, `/api/traveller/submissions/${encodeURIComponent(amend)}/countries`, { method: 'POST', body: JSON.stringify({ items, consentGiven: true, termsVersion: acceptedTerms(form) }) });
			else await api.call(cookies, '/api/traveller/submissions', { method: 'POST', body: JSON.stringify({ items, consentGiven: true, homeAnswers, termsVersion: acceptedTerms(form) }) });
		} catch (error) {
			return fail(400, await refusedToSend(error, locals.locale));
		}
		// Ahmad 22 December 2026: a payment due goes straight to the payment page, which returns to the applications page.
		const checkout = await applicationCheckout(cookies);
		if (checkout) leaveTo(checkout);
		redirect(303, '/applications?submitted=1');
	}
};
