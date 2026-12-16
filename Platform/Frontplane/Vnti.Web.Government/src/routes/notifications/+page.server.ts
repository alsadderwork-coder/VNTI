import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { NotificationTemplateCatalogue } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireConfiguration(locals);
	return { catalogue: await api.call<NotificationTemplateCatalogue>(cookies, countryPath('/notification-templates')).catch(onSessionEnd) };
};

export const actions: Actions = {
	save: async ({ request, cookies, locals }) => {
		requireConfiguration(locals);
		const form = await request.formData();
		const input = {
			eventKey: String(form.get('eventKey') ?? ''),
			language: String(form.get('language') ?? ''),
			channel: String(form.get('channel') ?? ''),
			subject: String(form.get('subject') ?? ''),
			body: String(form.get('body') ?? '')
		};
		try {
			const saved = await api.call<{ templateVersion: number }>(cookies, countryPath('/notification-templates'), { method: 'POST', body: JSON.stringify(input) });
			return { done: i18n(locals.locale).t('notif.done.saved', { version: saved.templateVersion }) };
		} catch (error) {
			return fail(400, { error: message(error), ...input });
		}
	}
};
