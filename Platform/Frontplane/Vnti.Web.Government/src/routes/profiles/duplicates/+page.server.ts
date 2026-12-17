import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { DuplicateCase } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	const account = requireProfiles(locals, HP.duplicateReview);
	const all = url.searchParams.get('all') === '1';
	const cases = await homeApi.call<DuplicateCase[]>(cookies, `/api/platform/duplicates?openOnly=${!all}`).catch(onProfileSessionEnd);
	return { cases, all, self: account.id };
};

export const actions: Actions = {
	default: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.duplicateReview);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/duplicates/${f.get('id')}/resolve`, { duplicate: f.get('decision') === 'duplicate', reason: String(f.get('reason') ?? '').trim() }, i18n(locals.locale).t('prof.done.resolved'));
	}
};
