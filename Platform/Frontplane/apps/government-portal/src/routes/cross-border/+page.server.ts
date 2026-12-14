import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireSupervisor } from '#lib/server/supervisor.js';
import type { CrossBorderView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireSupervisor(locals);
	const all = url.searchParams.get('all') === '1';
	const requests = await api
		.call<CrossBorderView[]>(cookies, countryPath(`/cross-border-requests/incoming?openOnly=${!all}`))
		.catch(onSessionEnd);
	return { requests, all };
};

export const actions: Actions = {
	decide: async ({ request, cookies, locals }) => {
		requireSupervisor(locals);
		const form = await request.formData();
		const release = form.get('decision') === 'release';
		try {
			await api.call(cookies, countryPath(`/cross-border-requests/${form.get('id')}/decide`), {
				method: 'POST',
				body: JSON.stringify({
					release,
					scope: release ? form.getAll('scope').map(String) : [],
					note: String(form.get('note') ?? '').trim()
				})
			});
			return { done: i18n(locals.locale).t(release ? 'xb.done.released' : 'xb.done.refused') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
