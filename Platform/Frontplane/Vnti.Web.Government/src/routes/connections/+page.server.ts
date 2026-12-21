import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { WorkflowConnectionAdmin } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

// OP item 26: connections HTTP steps call, managed here under dual control. The secret is sent once and never shown.
export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requirePermission(locals, P.connectionsManage);
	const connections = await api.call<WorkflowConnectionAdmin[]>(cookies, countryPath('/workflow/connections/manage')).catch(onSessionEnd);
	return { connections, me: account.id };
};

const text = (form: FormData, key: string) => String(form.get(key) ?? '').trim();

export const actions: Actions = {
	propose: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const name = text(form, 'name');
		try {
			await api.call(cookies, countryPath(`/workflow/connections/${encodeURIComponent(name)}`), {
				method: 'PUT',
				body: JSON.stringify({
					baseUrl: text(form, 'baseUrl'),
					allowedHost: text(form, 'allowedHost') || null,
					description: text(form, 'description') || null,
					authHeader: text(form, 'authHeader') || null,
					authScheme: text(form, 'authScheme') || null,
					secret: String(form.get('secret') ?? '') || null,
					clearSecret: form.get('clearSecret') === 'on',
					timeoutSeconds: Number(form.get('timeoutSeconds') ?? 10),
					personalData: form.get('personalData') === 'on',
					reason: text(form, 'reason')
				})
			});
			return { done: i18n(locals.locale).t('con.done.proposed') };
		} catch (error) {
			return fail(400, { error: message(error), name });
		}
	},
	remove: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/workflow/connections/${encodeURIComponent(text(form, 'name'))}/removal`), {
				method: 'POST',
				body: JSON.stringify({ reason: text(form, 'reason') })
			});
			return { done: i18n(locals.locale).t('con.done.removalProposed') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	decide: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const approve = form.get('approve') === 'true';
		try {
			await api.call(cookies, countryPath(`/workflow/connection-changes/${encodeURIComponent(text(form, 'change'))}/decision`), {
				method: 'POST',
				body: JSON.stringify({ approve, note: text(form, 'note') || null })
			});
			return { done: i18n(locals.locale).t(approve ? 'con.done.applied' : 'con.done.rejected') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
