import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { ProfileView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export interface DataRequestView {
	id: string;
	kind: 'Correction' | 'Restriction' | 'Deletion';
	status: string;
	reason: string;
	proposed: { givenNames: string; surname: string; dateOfBirth: string; nationality: string } | null;
	createdAt: string;
	decisionNote: string | null;
	decidedAt: string | null;
	erasureDueAt: string | null;
}

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireAccount(locals);
	const [requests, profile] = await Promise.all([
		api.call<DataRequestView[]>(cookies, '/api/traveller/data-requests').catch(onSessionEnd),
		api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd)
	]);
	return { requests, personal: profile.personal };
};

export const actions: Actions = {
	request: async ({ request, cookies, locals }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const kind = String(form.get('kind'));
		const body: Record<string, unknown> = { kind, reason: String(form.get('reason') ?? '').trim() };
		if (kind === 'Correction') {
			body.proposed = {
				givenNames: String(form.get('givenNames') ?? '').trim(),
				surname: String(form.get('surname') ?? '').trim(),
				dateOfBirth: String(form.get('dateOfBirth') ?? ''),
				nationality: String(form.get('nationality') ?? '').trim().toUpperCase()
			};
		}
		try {
			await api.call(cookies, '/api/traveller/data-requests', { method: 'POST', body: JSON.stringify(body) });
			return { done: t('data.request.sent') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
