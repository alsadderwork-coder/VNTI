import { error, fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { AccessView, PermissionModule } from '#lib/access.js';
import type { StaffAccount } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requirePermission(locals, P.rolesManage);
	const [access, modules, users] = await Promise.all([
		api.call<AccessView>(cookies, countryPath(`/users/${params.id}/access`)).catch(onSessionEnd),
		api.call<PermissionModule[]>(cookies, countryPath('/roles/catalogue')),
		api.call<StaffAccount[]>(cookies, countryPath('/users')).catch(() => [] as StaffAccount[])
	]);
	const user = users.find((u) => u.id === params.id);
	if (!user) error(404, 'Account not found.');
	return { access, modules, user, self: account.id === params.id };
};

export const actions: Actions = {
	add: async ({ request, cookies, params, locals }) => {
		const f = await request.formData();
		const iso = (v: FormDataEntryValue | null) => (v ? new Date(String(v)).toISOString() : null);
		try {
			await api.call(cookies, countryPath(`/users/${params.id}/exceptions`), {
				method: 'POST',
				body: JSON.stringify({ permission: f.get('permission'), grant: f.get('grant') === 'true', startsAt: iso(f.get('startsAt')), endsAt: iso(f.get('endsAt')), reason: String(f.get('reason') ?? '').trim() })
			});
			return { done: i18n(locals.locale).t('acc.done.added') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	revoke: async ({ request, cookies, params, locals }) => {
		const f = await request.formData();
		try {
			await api.call(cookies, countryPath(`/users/${params.id}/exceptions/${f.get('exception')}/revoke`), { method: 'POST' });
			return { done: i18n(locals.locale).t('acc.done.revoked') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
