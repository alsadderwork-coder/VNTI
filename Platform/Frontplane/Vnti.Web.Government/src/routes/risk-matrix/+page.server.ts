import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { Catalogue } from '#lib/designer/types.js';
import type { RiskMatrix } from '#lib/settings/RiskMatrixEditor.svelte';
import type { SettingsVersion } from '../settings/+page.server.js';
import type { Actions, PageServerLoad } from './$types';

export type RiskTestResult = {
	problems: string[];
	result: { level: string; likelihood: number; severity: number; score: number; matched: { id: string; name: string; axis: string; score: number; explanation: string }[] } | null;
};

/**
 * ADR-055: the risk matrix builder on its own page. It edits the risk part of the country settings: the newest draft
 * when there is one, otherwise a new draft made from the settings in force. Activation stays on Country settings, by
 * a second administrator (dual control, ADR-039).
 */
export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requirePermission(locals, P.settingsManage);
	const [versions, catalogue] = await Promise.all([
		api.call<SettingsVersion[]>(cookies, countryPath('/settings')).catch(onSessionEnd),
		api.call<Catalogue>(cookies, countryPath('/workflow/catalogue')).catch(() => null)
	]);
	const draft = versions.filter((v) => v.status === 'Draft').sort((a, b) => b.versionNumber - a.versionNumber)[0] ?? null;
	const active = versions.find((v) => v.status === 'Active') ?? null;
	return { draft, active, catalogue, me: account.id };
};

function matrixOf(f: FormData): RiskMatrix | null {
	try {
		return JSON.parse(String(f.get('riskJson') ?? '')) as RiskMatrix;
	} catch {
		return null;
	}
}

export const actions: Actions = {
	test: async ({ request, cookies }) => {
		const f = await request.formData();
		let facts: Record<string, string> = {};
		try {
			facts = JSON.parse(String(f.get('factsJson') ?? '{}'));
		} catch {
			/* empty facts */
		}
		try {
			const result = await api.call<RiskTestResult>(cookies, countryPath('/settings/risk/test'), { method: 'POST', body: JSON.stringify({ matrix: matrixOf(f), facts }) });
			return { tested: result };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	save: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		const t = i18n(locals.locale).t;
		const risk = matrixOf(f);
		if (!risk) return fail(400, { error: t('rm.invalid') });
		try {
			const versions = await api.call<SettingsVersion[]>(cookies, countryPath('/settings'));
			const draftId = String(f.get('draftId') ?? '');
			const draft = versions.find((v) => v.id === draftId && v.status === 'Draft');
			if (draft) {
				await api.call(cookies, countryPath(`/settings/${draft.id}`), { method: 'PUT', body: JSON.stringify({ name: draft.name, description: draft.description ?? null, body: { ...draft.body, risk } }) });
				return { done: t('rm.done.saved', { version: draft.versionNumber }) };
			}
			const active = versions.find((v) => v.status === 'Active');
			const created = await api.call<SettingsVersion>(cookies, countryPath('/settings'), {
				method: 'POST',
				body: JSON.stringify({ name: t('rm.draftName'), description: t('rm.draftDescription'), body: { ...(active?.body ?? {}), risk } })
			});
			return { done: t('rm.done.created', { version: created.versionNumber }) };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
