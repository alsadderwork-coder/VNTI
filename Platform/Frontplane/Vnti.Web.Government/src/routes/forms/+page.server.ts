import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { CountryFormSummary } from '#lib/forms/types.js';
import type { Actions, PageServerLoad } from './$types';

/** ADR-059: the forms library (as AMAN's Forms in system configuration). */
export const load: PageServerLoad = async ({ locals, cookies }) => {
	requirePermission(locals, P.productsManage);
	return { forms: await api.call<CountryFormSummary[]>(cookies, countryPath('/forms')).catch(onSessionEnd) };
};

export const actions: Actions = {
	delete: async ({ request, cookies, locals }) => {
		const code = String((await request.formData()).get('code') ?? '');
		try {
			await api.call(cookies, countryPath(`/forms/${encodeURIComponent(code)}/delete`), { method: 'POST' });
			return { done: i18n(locals.locale).t('frm.deleted') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
