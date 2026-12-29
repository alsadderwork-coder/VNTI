import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { i18n } from '#lib/i18n.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { clearFlow, flowOf, writeFlow } from '#lib/server/flow.js';
import { addableServices } from '#lib/server/offer.js';
import type { CatalogueItem, CountryProfile, DraftView, FirstApprovalPreview, SubmissionView, TravellerAttachment } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	const [drafts, catalogue, sent, submissions, countries, firstApproval] = await Promise.all([
		api.call<DraftView[]>(cookies, '/api/traveller/applications').catch(onSessionEnd),
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		// ADR-040: the documents sent with each application.
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments?sent=true').catch(() => [] as TravellerAttachment[]),
		// ADR-049: submissions to several countries, with the status the traveller sees.
		api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(() => [] as SubmissionView[]),
		api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : [])),
		api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null)
	]);
	// Reconsideration windows per destination product, as published (FR-APP-014).
	const reconsideration = Object.fromEntries(catalogue.map((c) => [`${c.destination}:${c.productCode}`, c.publication.reconsiderationDays ?? null]));
	// ADR-051: one application per traveller, shown with its countries; older closed ones stay listed.
	// An unpaid one is a draft and does not count yet (ADR-083).
	const open = submissions.find((x) => x.open && x.subStatus !== 'Draft') ?? null;
	return { drafts, reconsideration, sent, submissions, open, canAdd: !!open && addableServices(catalogue, countries, firstApproval, open).length > 0, submitted: url.searchParams.has('submitted') };
};

async function post(cookies: Parameters<typeof api.call>[0], path: string, body?: unknown) {
	try {
		await api.call(cookies, path, { method: 'POST', body: JSON.stringify(body ?? {}) });
		return { done: true };
	} catch (error) {
		return fail(400, { error: message(error) });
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
		return { discarded: true };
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
		return post(cookies, `/api/traveller/submissions/${form.get('id')}/renew`, { consentGiven: form.get('consent') === 'on', applications });
	},
	// ADR-028: lost or replaced phone; every destination cancels its wallet copies and sends a new offer.
	walletReset: async ({ cookies }) => {
		const result = await post(cookies, '/api/traveller/wallet/reset');
		return 'done' in result ? { walletReset: true } : result;
	}
};
