import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { ApiError, message } from '@vnti/bff';
import { i18n } from '#lib/i18n.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { clearFlow, flowOf, writeFlow } from '#lib/server/flow.js';
import { acceptedTerms, refusedToSend, termsVersion } from '#lib/server/shared-content.js';
import { moreCountries } from '#lib/server/offer.js';
import { captureUrl, takeIdentityResult } from '#lib/server/capture.js';
import { verifyIdentity } from '#lib/server/profile-actions.js';
import { renewable } from '#lib/applications.js';
import type { CatalogueItem, CountryProfile, FirstApprovalPreview, ProfileView, SubmissionView, TravellerAttachment } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/** ADR-088: one application with what each country decides on it. The list is the page above. */
export const load: PageServerLoad = async ({ locals, cookies, url, params }) => {
	requireAccount(locals, url);
	const [submissions, catalogue, sent, countries, firstApproval, terms] = await Promise.all([
		api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(onSessionEnd),
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		// ADR-040: the documents sent with each application.
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments?sent=true').catch(() => [] as TravellerAttachment[]),
		api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : [])),
		api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null),
		termsVersion()
	]);
	const submission = submissions.find((s) => s.id === params.id);
	if (!submission) redirect(303, '/applications');
	// Reconsideration windows per destination product, as published (FR-APP-014).
	const reconsideration = Object.fromEntries(catalogue.map((c) => [`${c.destination}:${c.productCode}`, c.publication.reconsiderationDays ?? null]));
	// ADR-086: a renewal needs a new identity check first.
	const profile = submission.open && renewable(submission).length ? await api.call<ProfileView>(cookies, '/api/traveller/profile') : null;
	const result = takeIdentityResult(cookies);
	return {
		submission,
		more: moreCountries(catalogue, countries, firstApproval, submission),
		termsVersion: terms,
		reconsideration,
		sent,
		submitted: url.searchParams.has('submitted'),
		identityCheckDue: !!profile?.identityCheckDue,
		identityCapture: captureUrl(url.origin, `/applications/${submission.id}`),
		identityChecked: result !== undefined,
		identityError: result ?? null
	};
};

async function post(cookies: Parameters<typeof api.call>[0], path: string, body?: unknown) {
	try {
		await api.call(cookies, path, { method: 'POST', body: JSON.stringify(body ?? {}) });
		return { done: true };
	} catch (error) {
		return fail(400, { error: message(error), code: error instanceof ApiError ? error.code : undefined });
	}
}

export const actions: Actions = {
	/** O37: the answer with one file per requested document ("rfi-1", ...) and the answers to the request's form ("form:<field>"). */
	respond: async ({ request, cookies }) => {
		const form = await request.formData();
		const files: { code: string; fileName: string; mediaType: string; contentBase64: string }[] = [];
		for (const [key, value] of form.entries()) {
			if (!key.startsWith('rfi-') || typeof value === 'string' || value.size === 0) continue;
			files.push({ code: key, fileName: value.name, mediaType: value.type, contentBase64: Buffer.from(await value.arrayBuffer()).toString('base64') });
		}
		const answers = Object.fromEntries([...form.keys()].filter((k) => k.startsWith('form:')).map((k) => [k.slice(5), String(form.get(k) ?? '').trim()]));
		return post(cookies, `/api/traveller/applications/${form.get('id')}/response`, {
			informationRequestId: form.get('requestId'),
			response: String(form.get('response') ?? '').trim(),
			answers,
			files
		});
	},
	// ADR-083: an unpaid application is changed in the guided steps, where sending it again replaces it.
	draftEdit: async ({ request, cookies, url }) => {
		const id = String((await request.formData()).get('id'));
		const draft = (await api.call<SubmissionView[]>(cookies, '/api/traveller/submissions')).find((s) => s.id === id && s.subStatus === 'Draft');
		if (!draft) redirect(303, '/applications');
		const flow = flowOf(draft);
		// Answers too long for the cookie are asked again.
		if (!writeFlow(cookies, flow, url.protocol === 'https:')) writeFlow(cookies, { ...flow, answers: {} }, url.protocol === 'https:');
		redirect(303, '/application?step=countries');
	},
	draftDiscard: async ({ request, cookies }) => {
		const result = await post(cookies, `/api/traveller/submissions/${(await request.formData()).get('id')}/discard`);
		if (!('done' in result)) return result;
		clearFlow(cookies);
		redirect(303, '/applications?discarded=1');
	},
	withdraw: async ({ request, cookies }) => {
		const form = await request.formData();
		return post(cookies, `/api/traveller/applications/${form.get('id')}/withdraw`);
	},
	reconsider: async ({ request, cookies }) => {
		const form = await request.formData();
		return post(cookies, `/api/traveller/applications/${form.get('id')}/reconsideration`, { grounds: String(form.get('grounds') ?? '').trim() });
	},
	walletCode: async ({ request, cookies }) => {
		const form = await request.formData();
		const result = await post(cookies, `/api/traveller/applications/${form.get('id')}/wallet-code`);
		return 'done' in result ? { walletCodeSent: String(form.get('id')) } : result;
	},
	relink: async ({ request, cookies }) => {
		const form = await request.formData();
		return post(cookies, `/api/traveller/applications/${form.get('id')}/relink`);
	},
	// ADR-051 decision 4: renew the ticked countries of the application, with the same answers; each decides again.
	renewApplication: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const applications = form.getAll('application').map(String);
		if (applications.length === 0) return fail(400, { error: i18n(locals.locale).t('apply.chooseOne') });
		try {
			await api.call(cookies, `/api/traveller/submissions/${form.get('id')}/renew`, { method: 'POST', body: JSON.stringify({ consentGiven: form.get('consent') === 'on', applications, termsVersion: acceptedTerms(form) }) });
			return { done: true };
		} catch (error) {
			return fail(400, { ...(await refusedToSend(error, locals.locale)), code: error instanceof ApiError ? error.code : undefined });
		}
	},
	/** ADR-086: the identity check for a renewal, where no provider's page is set up. */
	identity: verifyIdentity
};
