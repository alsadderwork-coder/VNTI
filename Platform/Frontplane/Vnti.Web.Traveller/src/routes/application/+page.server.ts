import { fail, redirect } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { members as loadMembers } from '#lib/server/members.js';
import { captureUrl, takeIdentityResult } from '#lib/server/capture.js';
import { offeredServices } from '#lib/server/offer.js';
import { clearFlow, readFlow, steps, writeFlow, type Step } from '#lib/server/flow.js';
import * as profileActions from '#lib/server/profile-actions.js';
import { applicationCheckout } from '#lib/server/checkout.js';
import { leaveTo } from '#lib/server/leave.js';
import { homeApprovalAsking } from '#lib/profile/documents.js';
import { controlsOf, formFor } from '@vnti/ui/applicant-form.svelte';
import { i18n } from '#lib/i18n.js';
import type { CatalogueItem, CountryProfile, DocumentTypeView, Employer, FirstApprovalPreview, ProfileView, SubmissionView, TravellerAttachment } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/**
 * ADR-063 (walkthrough item 18): one guided flow for a new application. 1 details and passport, 2 countries, 3 only what
 * those countries ask for, 4 identity verification, 5 review, consent and submit once (payment follows on the
 * application page). Each step saves what it collects; a later step opens only when the earlier ones are complete.
 */
const key = (item: CatalogueItem) => `${item.destination}:${item.productCode}`;

async function context(cookies: Parameters<typeof api.call>[0]) {
	const [profile, catalogue, countries, firstApproval, submissions, uploads, documentTypes, employer, { members, home }] = await Promise.all([
		api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd),
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : [])),
		api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null),
		api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(() => [] as SubmissionView[]),
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments').catch(() => [] as TravellerAttachment[]),
		api.call<DocumentTypeView[]>(cookies, '/api/traveller/document-types').catch(() => [{ code: 'P', label: 'Passport', travelDocument: true }]),
		api.call<{ employer: Employer | null }>(cookies, '/api/traveller/profile/employer').then((r) => r.employer).catch(() => null),
		loadMembers()
	]);
	return { profile, catalogue, countries, firstApproval, submissions, uploads, documentTypes, employer, members, home };
}

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals);
	const c = await context(cookies);
	// ADR-051 decision 2: one application at a time; while it is open, countries are added on the apply page.
	if (c.submissions.some((s) => s.open)) redirect(303, '/applications');
	const flow = readFlow(cookies);
	const offered = offeredServices(c.catalogue, c.countries, c.firstApproval);
	const chosen = offered.filter((i) => flow.countries.includes(i.destination));
	const passport = c.profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P');
	const profileDocs = c.uploads.filter((u) => u.destination === '*');
	// ADR-063 (walkthrough item 12): the hosting country may withhold a document type from a destination; such a type is
	// not asked for, and the review step warns before payment that the destination decides without it.
	const withheldSet = new Set(c.countries.find((p) => p.country === c.home)?.withheldDocuments ?? []);
	const isWithheld = (destination: string, code: string) => withheldSet.has(`${destination}:${code}`);
	// The home country's approval may ask for documents of its own (Jordan: a bank statement).
	const homeAsking = homeApprovalAsking(c.firstApproval);
	const missingDocs = [...homeAsking, ...chosen].flatMap((i) => (i.publication.attachments ?? []).filter((r) => r.required && !isWithheld(i.destination, r.code) && !profileDocs.some((u) => u.requirementCode === r.code)).map((r) => ({ country: i.destination, requirement: r, defaultLanguage: i.publication.defaultLanguage })));
	const withheld = chosen.flatMap((i) => (i.publication.attachments ?? []).filter((r) => isWithheld(i.destination, r.code)).map((r) => ({ country: i.destination, requirement: r, defaultLanguage: i.publication.defaultLanguage })));
	const employerMissing = chosen.some((i) => i.publication.identity?.employerRequired) && !c.employer;
	const nationality = c.profile.personal?.nationality ?? c.profile.registeredNationality ?? null;
	const answersMissing = chosen.some((i) => {
		const answers = flow.answers[key(i)] ?? {};
		const required = [...i.publication.questions.filter((q) => q.required).map((q) => q.id), ...controlsOf(formFor(i.publication.forms, nationality)?.layout).filter((x) => x.kind !== 'heading' && x.required).map((x) => x.id)];
		return required.some((id) => !answers[id]);
	});
	const done: Record<Step, boolean> = {
		details: !!c.profile.personal && !!passport,
		countries: chosen.length > 0,
		requirements: chosen.length > 0 && missingDocs.length === 0 && !employerMissing && !answersMissing,
		identity: c.profile.status === 'Active',
		review: false
	};
	const firstOpen = steps.find((s) => !done[s]) ?? 'review';
	const asked = (url.searchParams.get('step') ?? firstOpen) as Step;
	const reachable = steps.slice(0, steps.indexOf(firstOpen) + 1);
	const step: Step = steps.includes(asked) && reachable.includes(asked) ? asked : firstOpen;
	return {
		step,
		done,
		profile: c.profile,
		documentTypes: c.documentTypes,
		homeCountry: c.home,
		homeNationality: c.members.find((m) => m.country === c.home)?.nationality ?? '',
		otherMemberNationalities: c.members.filter((m) => m.country !== c.home).map((m) => m.nationality),
		offered,
		chosen: flow.countries,
		answers: flow.answers,
		catalogue: c.catalogue,
		homeAsking,
		uploads: profileDocs,
		missingDocs,
		withheld,
		employer: c.employer,
		firstApproval: c.firstApproval,
		nationality,
		// Ahmad 22 December 2026: the identity check runs on the provider's hosted page and comes back here.
		identityCapture: captureUrl(url.origin, '/application'),
		identityError: takeIdentityResult(cookies) ?? null
	};
};

const secure = (url: URL) => url.protocol === 'https:';

export const actions: Actions = {
	details: async (event) => {
		const result = await profileActions.saveDetails(event);
		if ('status' in result) return result;
		redirect(303, '/application');
	},
	personal: profileActions.savePersonal,
	document: profileActions.saveDocument,
	employer: profileActions.saveEmployer,
	contact: profileActions.saveContact,
	identity: profileActions.verifyIdentity,
	countries: async ({ request, cookies, url, locals }) => {
		const form = await request.formData();
		const countries = form.getAll('country').map(String);
		if (countries.length === 0) return fail(400, { section: 'countries', error: i18n(locals.locale).t('apply.chooseOne') });
		const flow = readFlow(cookies);
		writeFlow(cookies, { countries, answers: Object.fromEntries(Object.entries(flow.answers).filter(([k]) => countries.includes(k.split(':')[0]))) }, secure(url));
		redirect(303, '/application?step=requirements');
	},
	answers: async ({ request, cookies, url, locals }) => {
		const form = await request.formData();
		// Ahmad 22 December 2026: one Continue saves the employer with the answers.
		const employerError = await profileActions.saveEmployerFields(cookies, form, locals.locale);
		if (employerError) return fail(400, { section: 'employer', error: employerError });
		const flow = readFlow(cookies);
		const answers: Record<string, Record<string, string>> = {};
		for (const [name, value] of form.entries()) {
			const [destination, product, id] = name.split(':');
			if (!destination || !product || !id) continue;
			(answers[`${destination}:${product}`] ??= {})[id] = String(value).trim();
		}
		if (!writeFlow(cookies, { ...flow, answers }, secure(url))) return fail(400, { section: 'answers', error: i18n(locals.locale).t('flow.answersTooLong') });
		redirect(303, '/application?step=identity');
	},
	submit: async ({ request, cookies, locals }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		if (form.get('consent') !== 'on') return fail(400, { section: 'review', error: t('apply.consentRequired') });
		const flow = readFlow(cookies);
		const catalogue = await api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : []));
		const countries = await api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : []));
		const firstApproval = await api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null);
		const items = offeredServices(catalogue, countries, firstApproval)
			.filter((i) => flow.countries.includes(i.destination))
			.map((i) => ({
				destination: i.destination,
				productCode: i.productCode,
				expedited: form.get(`${key(i)}:expedite`) === 'on',
				priority: false,
				travelDocument: 'P',
				answers: flow.answers[key(i)] ?? {}
			}));
		if (items.length === 0) return fail(400, { section: 'review', error: t('apply.chooseOne') });
		const homeAnswers = Object.fromEntries([...form.entries()].filter(([k]) => k.startsWith('home:')).map(([k, v]) => [k.slice(5), String(v).trim()]));
		try {
			await api.call(cookies, '/api/traveller/submissions', { method: 'POST', body: JSON.stringify({ items, consentGiven: true, homeAnswers }) });
		} catch (error) {
			// A second click on Submit: the first one already made the application, so go on to its payment.
			if (!(error instanceof ApiError && error.code === 'application-open')) return fail(400, { section: 'review', error: message(error) });
		}
		clearFlow(cookies);
		// Straight to the payment page when a fee is due (the home application fee), as with a real provider.
		const checkout = await applicationCheckout(cookies);
		if (checkout) leaveTo(checkout);
		redirect(303, '/applications?submitted=1');
	}
};
