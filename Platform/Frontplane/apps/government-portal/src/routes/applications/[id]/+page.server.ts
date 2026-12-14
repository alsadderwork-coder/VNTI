import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import type { CaseDetail, CrossBorderView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requireCaseworker(locals);
	const [detail, crossBorder] = await Promise.all([
		api.call<CaseDetail>(cookies, countryPath(`/applications/${params.id}`)),
		api.call<CrossBorderView[]>(cookies, countryPath(`/applications/${params.id}/cross-border-requests`))
	]).catch(onSessionEnd);
	return { detail, crossBorder, me: account.id };
};

async function post(cookies: Parameters<typeof api.call>[0], path: string, body?: unknown, done = 'Done.') {
	try {
		await api.call(cookies, countryPath(path), { method: 'POST', body: JSON.stringify(body ?? {}) });
		return { done };
	} catch (error) {
		return fail(400, { error: message(error) });
	}
}

export const actions: Actions = {
	legalHold: async ({ request, cookies, params }) => {
		const form = await request.formData();
		const hold = form.get('hold') === 'true';
		return post(cookies, `/applications/${params.id}/legal-hold`, { hold, reason: String(form.get('reason') ?? '').trim() }, hold ? 'Legal hold placed.' : 'Legal hold lifted.');
	},
	claim: ({ cookies, params }) => post(cookies, `/applications/${params.id}/claim`, undefined, 'Case claimed.'),
	decide: async ({ request, cookies, params }) => {
		const form = await request.formData();
		return post(
			cookies,
			`/applications/${params.id}/decision`,
			{
				outcome: form.get('outcome'),
				reasonCode: String(form.get('reasonCode') ?? '').trim(),
				reasonText: String(form.get('reasonText') ?? '').trim() || null
			},
			'Decision recorded.'
		);
	},
	resolveHit: async ({ request, cookies, params }) => {
		const form = await request.formData();
		return post(
			cookies,
			`/applications/${params.id}/screening-hits/${form.get('hitId')}/resolve`,
			{ resolution: form.get('resolution'), reason: String(form.get('reason') ?? '').trim() },
			'Screening hit resolved.'
		);
	},
	ask: async ({ request, cookies, params }) => {
		const form = await request.formData();
		return post(
			cookies,
			`/applications/${params.id}/cross-border-requests`,
			{
				sourceCountry: String(form.get('sourceCountry') ?? '').trim().toUpperCase(),
				purpose: String(form.get('purpose') ?? '').trim(),
				legalBasis: String(form.get('legalBasis') ?? '').trim(),
				scope: form.getAll('scope').map(String)
			},
			'Request sent. The other country decides what, if anything, to release.'
		);
	},
	rfi: async ({ request, cookies, params }) => {
		const form = await request.formData();
		return post(
			cookies,
			`/applications/${params.id}/information-requests`,
			{ question: String(form.get('question') ?? '').trim(), respondWithinDays: Number(form.get('days') ?? 7) },
			'Request sent to the traveller.'
		);
	}
};
