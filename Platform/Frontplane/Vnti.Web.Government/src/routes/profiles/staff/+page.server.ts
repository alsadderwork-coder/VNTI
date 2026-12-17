import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { StaffAccount } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/** Roles of the home service's staff (Vnti.Core Roles.StaffRolesFor(platform: true)). */
const roles = ['platform-reviewer', 'platform-admin'];

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requireProfiles(locals, HP.usersManage);
	const users = await homeApi.call<StaffAccount[]>(cookies, '/api/platform/users').catch(onProfileSessionEnd);
	return { users, roles, self: account.id };
};

const reason = (f: FormData) => String(f.get('reason') ?? '').trim();

export const actions: Actions = {
	invite: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.usersManage);
		const f = await request.formData();
		const email = String(f.get('email') ?? '').trim();
		return homePost(cookies, '/api/platform/users', { email, displayName: String(f.get('displayName') ?? '').trim(), role: f.get('role') }, i18n(locals.locale).t('staff.done.invited', { email }));
	},
	role: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.usersManage);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/users/${f.get('id')}/role`, { role: f.get('role'), reason: reason(f) }, i18n(locals.locale).t('staff.done.role', { email: String(f.get('email')) }));
	},
	active: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.usersManage);
		const f = await request.formData();
		const active = f.get('active') === 'true';
		return homePost(cookies, `/api/platform/users/${f.get('id')}/active`, { active, reason: reason(f) }, i18n(locals.locale).t(active ? 'staff.done.reactivated' : 'staff.done.deactivated', { email: String(f.get('email')) }));
	},
	unlock: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.usersManage);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/users/${f.get('id')}/unlock`, {}, i18n(locals.locale).t('staff.done.unlocked', { email: String(f.get('email')) }));
	},
	reinvite: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.usersManage);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/users/${f.get('id')}/reinvite`, {}, i18n(locals.locale).t('staff.done.reinvited', { email: String(f.get('email')) }));
	}
};
