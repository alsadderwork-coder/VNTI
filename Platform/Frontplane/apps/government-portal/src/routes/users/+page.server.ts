import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireCountryAdmin } from '#lib/server/supervisor.js';
import type { StaffAccount } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requireCountryAdmin(locals);
	return { users: await api.call<StaffAccount[]>(cookies, countryPath('/users')).catch(onSessionEnd), self: account.id };
};

async function post(cookies: Parameters<typeof api.call>[0], path: string, body: unknown, done: string) {
	try {
		await api.call(cookies, countryPath(path), { method: 'POST', body: JSON.stringify(body) });
		return { done };
	} catch (error) {
		return fail(400, { error: message(error) });
	}
}

export const actions: Actions = {
	invite: async ({ request, cookies, locals }) => {
		requireCountryAdmin(locals);
		const f = await request.formData();
		const email = String(f.get('email') ?? '').trim();
		return post(cookies, '/users', { email, displayName: String(f.get('displayName') ?? '').trim(), role: f.get('role') }, i18n(locals.locale).t('staff.done.invited', { email }));
	},
	role: async ({ request, cookies, locals }) => {
		requireCountryAdmin(locals);
		const f = await request.formData();
		return post(cookies, `/users/${f.get('id')}/role`, { role: f.get('role'), reason: String(f.get('reason') ?? '').trim() }, i18n(locals.locale).t('staff.done.role', { email: String(f.get('email')) }));
	},
	active: async ({ request, cookies, locals }) => {
		requireCountryAdmin(locals);
		const f = await request.formData();
		const active = f.get('active') === 'true';
		return post(cookies, `/users/${f.get('id')}/active`, { active, reason: String(f.get('reason') ?? '').trim() }, i18n(locals.locale).t(active ? 'staff.done.reactivated' : 'staff.done.deactivated', { email: String(f.get('email')) }));
	},
	unlock: async ({ request, cookies, locals }) => {
		requireCountryAdmin(locals);
		const f = await request.formData();
		return post(cookies, `/users/${f.get('id')}/unlock`, {}, i18n(locals.locale).t('staff.done.unlocked', { email: String(f.get('email')) }));
	},
	reinvite: async ({ request, cookies, locals }) => {
		requireCountryAdmin(locals);
		const f = await request.formData();
		return post(cookies, `/users/${f.get('id')}/reinvite`, {}, i18n(locals.locale).t('staff.done.reinvited', { email: String(f.get('email')) }));
	}
};
