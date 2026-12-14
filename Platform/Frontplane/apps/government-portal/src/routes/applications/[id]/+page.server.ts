import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { CaseDetail } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requireAccount(locals);
	const detail = await api.call<CaseDetail>(cookies, countryPath(`/applications/${params.id}`)).catch(onSessionEnd);
	return { detail, me: account.email };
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
