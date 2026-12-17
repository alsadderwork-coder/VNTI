import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { DataRequestCase } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireProfiles(locals, HP.dataRequestsDecide);
	const all = url.searchParams.get('all') === '1';
	const requests = await homeApi.call<DataRequestCase[]>(cookies, `/api/platform/data-requests?openOnly=${!all}`).catch(onProfileSessionEnd);
	return { requests, all };
};

export const actions: Actions = {
	default: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.dataRequestsDecide);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/data-requests/${f.get('id')}/decide`, { approve: f.get('decision') === 'approve', note: String(f.get('note') ?? '').trim() }, i18n(locals.locale).t('prof.done.decided'));
	}
};
