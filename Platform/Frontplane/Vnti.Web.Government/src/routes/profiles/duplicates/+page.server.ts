import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { i18n } from '#lib/i18n.js';
import type { DuplicateCase } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	const account = requireProfiles(locals, HP.duplicates);
	const all = url.searchParams.get('all') === '1';
	// OP item 1: date range of when it was opened (country's local days, last 30 days by default), checked by the API too.
	const { range, valid, from, to } = await listRange(url);
	let cases: DuplicateCase[] = [];
	if (valid) {
		try {
			cases = await homeApi.call<DuplicateCase[]>(cookies, `/api/platform/duplicates?openOnly=${!all}&from=${from}&to=${to}`);
		} catch (e) {
			const refused = rangeRefusal(e);
			if (!refused) onProfileSessionEnd(e);
			else range.errors = refused;
		}
	}
	return { range, cases, all, self: account.id };
};

export const actions: Actions = {
	default: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.duplicates);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/duplicates/${f.get('id')}/resolve`, { duplicate: f.get('decision') === 'duplicate', reason: String(f.get('reason') ?? '').trim() }, i18n(locals.locale).t('prof.done.resolved'));
	}
};
