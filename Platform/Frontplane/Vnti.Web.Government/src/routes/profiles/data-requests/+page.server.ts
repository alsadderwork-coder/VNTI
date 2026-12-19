import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { i18n } from '#lib/i18n.js';
import type { DataRequestCase } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireProfiles(locals, HP.dataRequests);
	const all = url.searchParams.get('all') === '1';
	// OP item 1: date range of when it was opened (country's local days, last 30 days by default), checked by the API too.
	const { range, valid, from, to } = await listRange(url);
	let requests: DataRequestCase[] = [];
	if (valid) {
		try {
			requests = await homeApi.call<DataRequestCase[]>(cookies, `/api/platform/data-requests?openOnly=${!all}&from=${from}&to=${to}`);
		} catch (e) {
			const refused = rangeRefusal(e);
			if (!refused) onProfileSessionEnd(e);
			else range.errors = refused;
		}
	}
	return { range, requests, all };
};

export const actions: Actions = {
	default: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.dataRequests);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/data-requests/${f.get('id')}/decide`, { approve: f.get('decision') === 'approve', note: String(f.get('note') ?? '').trim() }, i18n(locals.locale).t('prof.done.decided'));
	}
};
