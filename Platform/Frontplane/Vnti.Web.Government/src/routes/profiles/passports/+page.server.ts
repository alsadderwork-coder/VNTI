import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { i18n } from '#lib/i18n.js';
import type { PassportCase } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireProfiles(locals, HP.duplicates);
	const all = url.searchParams.get('all') === '1';
	// OP item 1: date range of when it was opened (country's local days, last 30 days by default), checked by the API too.
	const { range, valid, from, to } = await listRange(url);
	let cases: PassportCase[] = [];
	if (valid) {
		try {
			cases = await homeApi.call<PassportCase[]>(cookies, `/api/platform/document-reviews?openOnly=${!all}&from=${from}&to=${to}`);
		} catch (e) {
			const refused = rangeRefusal(e);
			if (!refused) onProfileSessionEnd(e);
			else range.errors = refused;
		}
	}
	return { range, cases, all };
};

export const actions: Actions = {
	default: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.duplicates);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/document-reviews/${f.get('id')}/decide`, { decision: String(f.get('decision') ?? ''), note: String(f.get('note') ?? '').trim() || null }, i18n(locals.locale).t('prof.done.decided'));
	}
};
