import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { AdapterHealth, AdapterSettings } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requireConfiguration(locals);
	const [adapters, health] = await Promise.all([
		api.call<AdapterSettings[]>(cookies, countryPath('/integrations/settings')),
		api.call<AdapterHealth[]>(cookies, countryPath('/integrations/health'))
	]).catch(onSessionEnd);
	return { adapters, health: Object.fromEntries(health.map((h) => [h.adapterId, h])), me: account.id };
};

export const actions: Actions = {
	propose: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const adapter = String(form.get('adapter') ?? '');
		try {
			await api.call(cookies, countryPath(`/integrations/${encodeURIComponent(adapter)}/settings`), {
				method: 'POST',
				body: JSON.stringify({ enabled: form.get('enabled') === 'true', timeoutSeconds: Number(form.get('timeout') ?? 0), reason: String(form.get('reason') ?? '').trim() })
			});
			return { done: i18n(locals.locale).t('int.done.proposed') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	decide: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const approve = form.get('approve') === 'true';
		try {
			await api.call(cookies, countryPath(`/integrations/settings/${encodeURIComponent(String(form.get('change') ?? ''))}/decide`), {
				method: 'POST',
				body: JSON.stringify({ approve, note: String(form.get('note') ?? '').trim() || null })
			});
			return { done: i18n(locals.locale).t(approve ? 'int.done.applied' : 'int.done.rejected') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
