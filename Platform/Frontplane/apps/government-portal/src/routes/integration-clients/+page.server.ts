import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { PermissionModule } from '#lib/access.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export type IntegrationClient = {
	id: string;
	clientId: string;
	name: string;
	description?: string | null;
	scopes: string[];
	networks: string[];
	status: 'Pending' | 'Active' | 'Suspended';
	createdBy: string;
	createdAt: string;
	approvedBy?: string | null;
	approvedAt?: string | null;
	secretRotatedAt?: string | null;
	lastUsedAt?: string | null;
	lastUsedFrom?: string | null;
};

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requirePermission(locals, P.integrationClientsManage);
	const [clients, modules] = await Promise.all([
		api.call<IntegrationClient[]>(cookies, countryPath('/integration-clients')).catch(onSessionEnd),
		api.call<PermissionModule[]>(cookies, countryPath('/roles/catalogue')).catch(() => [] as PermissionModule[])
	]);
	const scopes = modules.flatMap((m) => m.permissions).filter((p) => p.integrationAssignable);
	return { clients, scopes, me: account.id };
};

const lines = (v: FormDataEntryValue | null) =>
	String(v ?? '')
		.split(/[\s,]+/)
		.map((x) => x.trim())
		.filter(Boolean);

export const actions: Actions = {
	save: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		const id = String(f.get('id') ?? '');
		const body = JSON.stringify({ name: String(f.get('name') ?? '').trim(), description: String(f.get('description') ?? '').trim() || null, scopes: f.getAll('scope').map(String), networks: lines(f.get('networks')) });
		try {
			if (id) {
				await api.call(cookies, countryPath(`/integration-clients/${id}`), { method: 'PUT', body });
				return { done: i18n(locals.locale).t('ic.done.updated') };
			}
			const created = await api.call<{ client: { clientId: string }; secret: string }>(cookies, countryPath('/integration-clients'), { method: 'POST', body });
			// Shown once, to this administrator, in this response only.
			return { secret: created.secret, clientId: created.client.clientId };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	approve: async ({ request, cookies, locals }) => run(cookies, `/integration-clients/${(await request.formData()).get('id')}/approve`, undefined, i18n(locals.locale).t('ic.done.approved')),
	suspend: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		return run(cookies, `/integration-clients/${f.get('id')}/suspend`, { reason: String(f.get('reason') ?? '').trim() }, i18n(locals.locale).t('ic.done.suspended'));
	},
	reinstate: async ({ request, cookies, locals }) => run(cookies, `/integration-clients/${(await request.formData()).get('id')}/reinstate`, undefined, i18n(locals.locale).t('ic.done.reinstated')),
	rotate: async ({ request, cookies }) => {
		try {
			const rotated = await api.call<{ client: { clientId: string }; secret: string }>(cookies, countryPath(`/integration-clients/${(await request.formData()).get('id')}/rotate-secret`), { method: 'POST' });
			return { secret: rotated.secret, clientId: rotated.client.clientId };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};

async function run(cookies: Parameters<typeof api.call>[0], path: string, body: unknown, done: string) {
	try {
		await api.call(cookies, countryPath(path), { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });
		return { done };
	} catch (e) {
		return fail(400, { error: message(e) });
	}
}
