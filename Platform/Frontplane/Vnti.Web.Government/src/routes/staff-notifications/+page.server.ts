import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { HP, P } from '#lib/permissions.js';
import type { StaffNotifications } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

// ADR-071: messages workflow Notification steps left for the signed-in officer.
export const load: PageServerLoad = async ({ locals, cookies }) => {
	requirePermission(locals, P.applicationsRead, P.citizensRead, HP.trustStore);
	const notifications = await api.call<StaffNotifications>(cookies, countryPath('/staff-notifications')).catch(onSessionEnd);
	return { notifications };
};

export const actions: Actions = {
	// Opening a message marks it read, then goes to its case.
	open: async ({ request, cookies }) => {
		const form = await request.formData();
		const id = String(form.get('id') ?? '');
		const applicationId = String(form.get('applicationId') ?? '');
		try {
			await api.call(cookies, countryPath(`/staff-notifications/${encodeURIComponent(id)}/read`), { method: 'POST' });
		} catch (error) {
			return fail(400, { error: message(error) });
		}

		if (form.get('to') === 'trust-store') redirect(303, '/profiles/trust-store');
		redirect(303, applicationId ? `/applications/${encodeURIComponent(applicationId)}` : '/staff-notifications');
	},
	readAll: async ({ cookies }) => {
		try {
			await api.call(cookies, countryPath('/staff-notifications/read'), { method: 'POST' });
		} catch (error) {
			return fail(400, { error: message(error) });
		}

		return { done: true };
	}
};
