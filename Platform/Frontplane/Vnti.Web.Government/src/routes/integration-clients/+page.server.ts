import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { PermissionModule } from '#lib/access.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

/** Access this country gives: to another member country (memberCountry set) or to an outside system (ADR-047). */
export type IntegrationClient = {
	id: string;
	clientId: string;
	memberCountry?: string | null;
	name: string;
	description?: string | null;
	scopes: string[];
	networks: string[];
	status: 'Pending' | 'Active' | 'Suspended';
	createdBy: string;
	createdByName?: string | null;
	createdAt: string;
	changedBy: string;
	approvedBy?: string | null;
	approvedByName?: string | null;
	approvedAt?: string | null;
	secretRotatedAt?: string | null;
	hasTotpKey: boolean;
	totpRotatedAt?: string | null;
	lastUsedAt?: string | null;
	lastUsedFrom?: string | null;
	/** ADR-055: roles an outside system holds, and the period it may be used in. */
	roles?: string[] | null;
	accessFrom?: string | null;
	accessUntil?: string | null;
};

/** Access another member country gave this one. Secret and TOTP key are stored and never returned. */
export type PartnerCredential = { country: string; clientId?: string | null; savedBy?: string | null; savedAt?: string | null; lastTokenAt?: string | null; lastProblem?: string | null; lastProblemAt?: string | null };

export type ClientRoleOption = { code: string; name: string; permissions: string[] };
type Options = { members: string[]; countryModules: PermissionModule[]; systemModules: PermissionModule[]; systemRoles?: ClientRoleOption[] | null };
type Issued = { client: { clientId: string; name: string }; secret?: string | null; totpKey?: string | null };

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	const account = requirePermission(locals, P.integrationClientsManage);
	const [clients, options, partners] = await Promise.all([
		api.call<IntegrationClient[]>(cookies, countryPath('/integration-clients')),
		api.call<Options>(cookies, countryPath('/integration-clients/options')),
		api.call<PartnerCredential[]>(cookies, countryPath('/partner-credentials'))
	]).catch(onSessionEnd);
	return { clients, options, partners, received: url.searchParams.get('view') === 'received', me: account.id };
};

const lines = (v: FormDataEntryValue | null) =>
	String(v ?? '')
		.split(/[\s,]+/)
		.map((x) => x.trim())
		.filter(Boolean);
const text = (f: FormData, name: string) => String(f.get(name) ?? '').trim();

type Cookies = Parameters<typeof api.call>[0];

/** Calls the API and answers with one line, or with the refusal. */
async function run(cookies: Cookies, path: string, method: 'POST' | 'PUT' | 'DELETE', body: unknown, done: string) {
	try {
		await api.call(cookies, countryPath(path), { method, body: body === undefined ? undefined : JSON.stringify(body) });
		return { done };
	} catch (e) {
		return fail(400, { error: message(e) });
	}
}

/** A new secret or TOTP key goes to this administrator in this response only. */
async function issue(cookies: Cookies, path: string, body?: unknown) {
	try {
		const { client, secret, totpKey } = await api.call<Issued>(cookies, countryPath(path), { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });
		return { issued: { clientId: client.clientId, name: client.name, secret: secret ?? null, totpKey: totpKey ?? null } };
	} catch (e) {
		return fail(400, { error: message(e) });
	}
}

export const actions: Actions = {
	save: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		const id = text(f, 'id');
		const iso = (name: string) => (text(f, name) ? new Date(text(f, name)).toISOString() : null);
		const body = {
			name: text(f, 'name'),
			description: text(f, 'description') || null,
			scopes: f.getAll('scope').map(String),
			networks: lines(f.get('networks')),
			roles: f.getAll('role').map(String),
			accessFrom: iso('accessFrom'),
			accessUntil: iso('accessUntil')
		};
		return id ? run(cookies, `/integration-clients/${id}`, 'PUT', body, i18n(locals.locale).t('ic.done.updated')) : issue(cookies, '/integration-clients', { ...body, memberCountry: text(f, 'memberCountry') || null });
	},
	approve: async ({ request, cookies, locals }) => run(cookies, `/integration-clients/${text(await request.formData(), 'id')}/approve`, 'POST', undefined, i18n(locals.locale).t('ic.done.approved')),
	suspend: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		return run(cookies, `/integration-clients/${text(f, 'id')}/suspend`, 'POST', { reason: text(f, 'reason') }, i18n(locals.locale).t('ic.done.suspended'));
	},
	reinstate: async ({ request, cookies, locals }) => run(cookies, `/integration-clients/${text(await request.formData(), 'id')}/reinstate`, 'POST', undefined, i18n(locals.locale).t('ic.done.reinstated')),
	rotateSecret: async ({ request, cookies }) => issue(cookies, `/integration-clients/${text(await request.formData(), 'id')}/rotate-secret`),
	rotateTotp: async ({ request, cookies }) => issue(cookies, `/integration-clients/${text(await request.formData(), 'id')}/rotate-totp`),
	savePartner: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		const body = { clientId: text(f, 'clientId'), clientSecret: text(f, 'clientSecret'), totpKey: text(f, 'totpKey') };
		return run(cookies, `/partner-credentials/${encodeURIComponent(text(f, 'country'))}`, 'PUT', body, i18n(locals.locale).t('ic.done.partnerSaved'));
	},
	removePartner: async ({ request, cookies, locals }) => run(cookies, `/partner-credentials/${encodeURIComponent(text(await request.formData(), 'country'))}`, 'DELETE', undefined, i18n(locals.locale).t('ic.done.partnerRemoved'))
};
