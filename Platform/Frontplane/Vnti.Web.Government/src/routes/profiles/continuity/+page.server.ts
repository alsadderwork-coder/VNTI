import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { ContinuityCase } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireProfiles(locals, HP.duplicateReview);
	const all = url.searchParams.get('all') === '1';
	const cases = await homeApi.call<ContinuityCase[]>(cookies, `/api/platform/continuity?openOnly=${!all}`).catch(onProfileSessionEnd);
	return { cases, all };
};

export const actions: Actions = {
	default: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.duplicateReview);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/continuity/${f.get('id')}/decide`, { approve: f.get('decision') === 'approve', note: String(f.get('note') ?? '').trim() }, i18n(locals.locale).t('prof.done.decided'));
	}
};
