import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { PermissionModule, RoleView } from '#lib/access.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requirePermission(locals, P.rolesManage);
	const [roles, modules] = await Promise.all([
		api.call<RoleView[]>(cookies, countryPath('/roles')).catch(onSessionEnd),
		api.call<PermissionModule[]>(cookies, countryPath('/roles/catalogue'))
	]);
	return { roles, modules };
};

export const actions: Actions = {
	save: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		const code = String(f.get('code') ?? '').trim();
		try {
			await api.call(cookies, countryPath(`/roles/${encodeURIComponent(code)}`), {
				method: 'PUT',
				body: JSON.stringify({
					name: String(f.get('name') ?? '').trim(),
					nameAr: String(f.get('nameAr') ?? '').trim() || null,
					description: String(f.get('description') ?? '').trim() || null,
					permissions: f.getAll('permission').map(String),
					active: f.get('active') === 'on'
				})
			});
			return { done: i18n(locals.locale).t('roles.done.saved', { role: code }), saved: code };
		} catch (e) {
			return fail(400, { error: message(e), code });
		}
	}
};
