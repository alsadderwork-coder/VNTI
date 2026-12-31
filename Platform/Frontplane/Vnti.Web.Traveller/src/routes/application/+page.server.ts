import { fail, redirect } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { acceptedTerms, refusedToSend, termsVersion } from '#lib/server/shared-content.js';
import { cities } from '#lib/server/cities.js';
import { members as loadMembers } from '#lib/server/members.js';
import { captureUrl, registerUrl, takeIdentityResult } from '#lib/server/capture.js';
import { offeredServices } from '#lib/server/offer.js';
import { clearFlow, HOME, readFlow, steps, writeFlow, type Step } from '#lib/server/flow.js';
import * as profileActions from '#lib/server/profile-actions.js';
import { applicationCheckout } from '#lib/server/checkout.js';
import { leaveTo } from '#lib/server/leave.js';
import { homeApprovalAsking, identityReady, passportReady } from '#lib/profile/documents.js';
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
	const [profile, catalogue, countries, firstApproval, submissions, uploads, documentTypes, employer, { members, home }, cityLists, terms] = await Promise.all([
		api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd),
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : [])),
		api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null),
		api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(() => [] as SubmissionView[]),
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments').catch(() => [] as TravellerAttachment[]),
		api.call<DocumentTypeView[]>(cookies, '/api/traveller/document-types').catch(() => [{ code: 'P', label: 'Passport', travelDocument: true }]),
		api.call<{ employer: Employer | null }>(cookies, '/api/traveller/profile/employer').then((r) => r.employer).catch(() => null),
		loadMembers(),
		cities(),
		termsVersion()
	]);
	return { profile, catalogue, countries, firstApproval, submissions, uploads, documentTypes, employer, members, home, cities: cityLists, termsVersion: terms };
}

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	const c = await context(cookies);
	// ADR-051 decision 2: one application at a time; while it is open, countries are added on the apply page.
	// An unpaid one is a draft, which the new one replaces (ADR-083).
	if (c.submissions.some((s) => s.open && s.subStatus !== 'Draft')) redirect(303, '/applications');
	const flow = readFlow(cookies);
	const offered = offeredServices(c.catalogue, c.countries, c.firstApproval);
	const chosen = offered.filter((i) => flow.countries.includes(i.destination));
	const profileDocs = c.uploads.filter((u) => u.destination === '*');
	// ADR-063 (walkthrough item 12): the hosting country may withhold a document type from a destination; such a type is
	// not asked for, and the review step warns before payment that the destination decides without it.
	const withheldSet = new Set(c.countries.find((p) => p.country === c.home)?.withheldDocuments ?? []);
	const isWithheld = (destination: string, code: string) => withheldSet.has(`${destination}:${code}`);
	// The home country's approval may ask for documents of its own (Jordan: a bank statement).
	const homeAsking = homeApprovalAsking(c.firstApproval);
	const missingDocs = [...homeAsking, ...chosen].flatMap((i) => (i.publication.attachments ?? []).filter((r) => r.required && !isWithheld(i.destination, r.code) && !profileDocs.some((u) => u.requirementCode === r.code)).map((r) => ({ requirement: r, defaultLanguage: i.publication.defaultLanguage }))).filter((m, i, all) => all.findIndex((x) => x.requirement.code === m.requirement.code) === i);
	const withheld = chosen.flatMap((i) => (i.publication.attachments ?? []).filter((r) => isWithheld(i.destination, r.code)).map((r) => ({ country: i.destination, requirement: r, defaultLanguage: i.publication.defaultLanguage })));
	// ADR-097: the home country always receives the employment, the address and the phone of its own citizen; another country only when it asks.
	const homeApproves = c.firstApproval?.kind === 'home';
	const asks = {
		employer: homeApproves || chosen.some((i) => i.publication.identity?.employer),
		employerRequired: homeApproves || chosen.some((i) => i.publication.identity?.employerRequired),
		contact: homeApproves || chosen.some((i) => i.publication.identity?.address),
		contactRequired: homeApproves || chosen.some((i) => i.publication.identity?.addressRequired)
	};
	const employerMissing = asks.employerRequired && (!c.employer || !!flow.employer);
	const contactMissing = asks.contactRequired && (!c.profile.contact || !!flow.contact);
	const nationality = c.profile.personal?.nationality ?? c.profile.registeredNationality ?? null;
	const answersMissing = chosen.some((i) => {
		const answers = flow.answers[key(i)] ?? {};
		const required = [...i.publication.questions.filter((q) => q.required).map((q) => q.id), ...controlsOf(formFor(i.publication.forms, nationality)?.layout).filter((x) => x.kind !== 'heading' && x.required).map((x) => x.id)];
		return required.some((id) => !answers[id]);
	});
	const done: Record<Step, boolean> = {
		details: !!c.profile.personal && passportReady(c.profile),
		countries: chosen.length > 0,
		requirements: chosen.length > 0 && missingDocs.length === 0 && !employerMissing && !contactMissing && !answersMissing,
		identity: identityReady(c.profile),
		review: false
	};
	const firstOpen = steps.find((s) => !done[s]) ?? 'review';
	// ADR-086: a new application after an earlier one starts at its first step, with what is known filled in.
	const again = c.profile.identityCheckDue && flow.countries.length === 0;
	const asked = (url.searchParams.get('step') ?? (again ? 'details' : firstOpen)) as Step;
	const reachable = steps.slice(0, steps.indexOf(firstOpen) + 1);
	const step: Step = steps.includes(asked) && reachable.includes(asked) ? asked : firstOpen;
	return {
		step,
		done,
		replaces: c.submissions.some((s) => s.open),
		profile: c.profile,
		documentTypes: c.documentTypes,
		cities: c.cities,
		termsVersion: c.termsVersion,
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
		// What was typed before going back, when it was not complete enough for the profile.
		employer: flow.employer ?? c.employer,
		contact: flow.contact ?? c.profile.contact ?? null,
		asks,
		firstApproval: c.firstApproval,
		nationality,
		// Ahmad 22 December 2026: the identity check runs on the provider's hosted page and comes back here.
		identityCapture: captureUrl(url.origin, '/application'),
		identityError: takeIdentityResult(cookies) ?? null,
		registerUrl: registerUrl(c.profile)
	};
};

const secure = (url: URL) => url.protocol === 'https:';

/**
 * Ahmad 23 December 2026: going back must not lose what was typed. Back and the step links submit the step's form with
 * `go` set to the step to open, without the browser's required checks; what was typed is kept and that step opens.
 */
const goTo = (form: FormData) => {
	const go = String(form.get('go') ?? '') as Step;
	return steps.includes(go) ? go : null;
};

/** The answers in the form, by service (`JM:CODE`) or HOME, each a question or form field and its value. */
function answersIn(form: FormData) {
	const answers: Record<string, Record<string, string>> = {};
	for (const [name, value] of form.entries()) {
		const parts = name.split(':');
		const [group, id] = parts.length === 3 ? [`${parts[0]}:${parts[1]}`, parts[2]] : parts.length === 2 && parts[0] === HOME ? [HOME, parts[1]] : [];
		if (group && id) (answers[group] ??= {})[id] = String(value).trim();
	}
	return answers;
}

export const actions: Actions = {
	details: async (event) => {
		const go = goTo(await event.request.clone().formData());
		const result = await profileActions.saveDetails(event);
		if ('status' in result) return result;
		redirect(303, `/application?step=${go ?? 'next'}`);
	},
	personal: profileActions.savePersonal,
	document: profileActions.saveDocument,
	documentRemove: profileActions.removeDocument,
	employer: profileActions.saveEmployer,
	contact: profileActions.saveContact,
	identity: profileActions.verifyIdentity,
	countries: async ({ request, cookies, url, locals }) => {
		const form = await request.formData();
		const countries = form.getAll('country').map(String);
		const go = goTo(form);
		if (countries.length === 0 && !go) return fail(400, { section: 'countries', error: i18n(locals.locale).t('apply.chooseOne') });
		const flow = readFlow(cookies);
		// The answers of a country unticked by mistake stay while they fit in the cookie.
		if (!writeFlow(cookies, { ...flow, countries }, secure(url))) {
			writeFlow(cookies, { ...flow, countries, answers: Object.fromEntries(Object.entries(flow.answers).filter(([k]) => k === HOME || countries.includes(k.split(':')[0]))) }, secure(url));
		}
		redirect(303, `/application?step=${go ?? 'requirements'}`);
	},
	answers: async ({ request, cookies, url, locals }) => {
		const form = await request.formData();
		const go = goTo(form);
		// Ahmad 22 December 2026: one Continue saves the employer, the address and the phone with the answers.
		const employerError = await profileActions.saveEmployerFields(cookies, form, locals.locale);
		if (employerError && !go) return fail(400, { section: 'employer', error: employerError });
		const contactError = await profileActions.saveContactFields(cookies, form, locals.locale);
		if (contactError && !go) return fail(400, { section: 'contact', error: contactError });
		const flow = readFlow(cookies);
		const employer = employerError ? profileActions.employerDraft(form) : null;
		const contact = contactError ? profileActions.contactDraft(form) : null;
		if (!writeFlow(cookies, { ...flow, employer, contact, answers: { ...flow.answers, ...answersIn(form) } }, secure(url))) return fail(400, { section: 'answers', error: i18n(locals.locale).t('flow.answersTooLong') });
		redirect(303, `/application?step=${go ?? 'identity'}`);
	},
	/** Back or a step link from the review: keeps the answers to the home country's own questions. */
	review: async ({ request, cookies, url }) => {
		const form = await request.formData();
		const flow = readFlow(cookies);
		writeFlow(cookies, { ...flow, answers: { ...flow.answers, ...answersIn(form) } }, secure(url));
		redirect(303, `/application?step=${goTo(form) ?? 'review'}`);
	},
	submit: async ({ request, cookies, locals, url }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const homeAnswers = answersIn(form)[HOME] ?? {};
		const flow = readFlow(cookies);
		// Kept first, so a refusal below does not empty them.
		writeFlow(cookies, { ...flow, answers: { ...flow.answers, [HOME]: homeAnswers } }, secure(url));
		if (form.get('consent') !== 'on') return fail(400, { section: 'review', error: t('apply.consentRequired') });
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
		try {
			await api.call(cookies, '/api/traveller/submissions', { method: 'POST', body: JSON.stringify({ items, consentGiven: true, homeAnswers, termsVersion: acceptedTerms(form) }) });
		} catch (error) {
			// A second click on Submit: the first one already made the application, so go on to its payment.
			if (!(error instanceof ApiError && error.code === 'application-open')) return fail(400, { section: 'review', ...(await refusedToSend(error, locals.locale)) });
		}
		clearFlow(cookies);
		// Straight to the payment page when a fee is due (the home application fee), as with a real provider.
		const checkout = await applicationCheckout(cookies);
		if (checkout) leaveTo(checkout);
		redirect(303, '/applications?submitted=1');
	}
};
