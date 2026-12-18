import { error, fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { AccessView, PermissionModule, RoleView } from '#lib/access.js';
import type { StaffAccount } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requirePermission(locals, P.rolesManage);
	const [access, modules, users, roles] = await Promise.all([
		api.call<AccessView>(cookies, countryPath(`/users/${params.id}/access`)).catch(onSessionEnd),
		api.call<PermissionModule[]>(cookies, countryPath('/roles/catalogue')),
		api.call<StaffAccount[]>(cookies, countryPath('/users')).catch(() => [] as StaffAccount[]),
		api.call<RoleView[]>(cookies, countryPath('/roles')).catch(() => [] as RoleView[])
	]);
	const user = users.find((u) => u.id === params.id);
	if (!user) error(404, 'Account not found.');
	const updatedBy = access.attributes?.updatedBy;
	const updatedByName = updatedBy ? (users.find((u) => u.id === updatedBy)?.displayName ?? updatedBy) : null;
	return { access, modules, user, roles: roles.filter((r) => r.active), updatedByName, self: account.id === params.id };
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
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		// ADR-059: back to the table page once the change is saved.
		redirect(303, '/users?done=acc.done.added');
	},
	// ADR-055: attribute rules (ABAC) on top of the role.
	attributes: async ({ request, cookies, params, locals }) => {
		const f = await request.formData();
		const iso = (v: FormDataEntryValue | null) => (v ? new Date(String(v)).toISOString() : null);
		const networks = String(f.get('networks') ?? '')
			.split(/[\s,]+/)
			.map((n) => n.trim())
			.filter(Boolean);
		try {
			await api.call(cookies, countryPath(`/users/${params.id}/attributes`), {
				method: 'PUT',
				body: JSON.stringify({
					extraRoles: f.getAll('extraRoles').map(String),
					networks,
					accessFrom: iso(f.get('accessFrom')),
					accessUntil: iso(f.get('accessUntil')),
					maxGrantRisk: String(f.get('maxGrantRisk') ?? '') || null,
					reason: String(f.get('reason') ?? '').trim()
				})
			});
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		// ADR-059: back to the table page once the change is saved.
		redirect(303, '/users?done=abac.done');
	},
	revoke: async ({ request, cookies, params, locals }) => {
		const f = await request.formData();
		try {
			await api.call(cookies, countryPath(`/users/${params.id}/exceptions/${f.get('exception')}/revoke`), { method: 'POST' });
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		// ADR-059: back to the table page once the change is saved.
		redirect(303, '/users?done=acc.done.revoked');
	}
};
