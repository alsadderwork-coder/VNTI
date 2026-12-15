import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireSupervisor } from '#lib/server/supervisor.js';
import type { HomeAttestationCase } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

// ADR-028: this country, as home country, attests its own citizens on request. Supervisors decide.
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireSupervisor(locals);
	const all = url.searchParams.get('all') === '1';
	const cases = await api.call<HomeAttestationCase[]>(cookies, countryPath(`/home-attestations?openOnly=${!all}`)).catch(onSessionEnd);
	return { cases, all };
};

async function post(cookies: Parameters<typeof api.call>[0], path: string, body: unknown, done: string) {
	try {
		await api.call(cookies, countryPath(path), { method: 'POST', body: JSON.stringify(body) });
		return { done };
	} catch (error) {
		return fail(400, { error: message(error) });
	}
}

export const actions: Actions = {
	issue: async ({ request, cookies, locals }) => {
		requireSupervisor(locals);
		const form = await request.formData();
		const days = Number(form.get('validityDays') ?? '') || null;
		return post(cookies, `/home-attestations/${form.get('id')}/issue`, { validityDays: days, note: String(form.get('note') ?? '').trim() || null }, i18n(locals.locale).t('ha.done.issued'));
	},
	refuse: async ({ request, cookies, locals }) => {
		requireSupervisor(locals);
		const form = await request.formData();
		return post(cookies, `/home-attestations/${form.get('id')}/refuse`, { reason: String(form.get('reason') ?? '').trim() }, i18n(locals.locale).t('ha.done.refused'));
	},
	revoke: async ({ request, cookies, locals }) => {
		requireSupervisor(locals);
		const form = await request.formData();
		return post(cookies, `/home-attestations/${form.get('id')}/revoke`, { reason: String(form.get('reason') ?? '').trim() }, i18n(locals.locale).t('ha.done.revoked'));
	}
};
