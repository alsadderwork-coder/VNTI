import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { flagOf } from '@vnti/ui/flag-colours';
import { api, country, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P, can } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import { mainService } from '#lib/preclearance.js';
import type { CarrierPolicySettings, LegalBasisView, ProductVersionView } from '#lib/types.js';
import type { LabelRow } from '#lib/settings/LabelRows.svelte';
import type { RiskMatrix } from '#lib/settings/RiskMatrixEditor.svelte';
import type { Actions, PageServerLoad } from './$types';

export type Branding = { title?: string | null; titleAr?: string | null; slogan?: string | null; sloganAr?: string | null; primary?: string | null; accent?: string | null; sidebar?: string | null; loginBackdrop?: string | null; logo?: string | null };
export type Applications = { acceptNonMemberNationals: boolean; reapplyAfterDays?: number; acceptPartiallyVerified?: boolean; trustOtherConfirmations?: boolean; minimumAge?: number; minimumPassportValidityMonths?: number; chipPassportRequired?: boolean; clearanceWindowHours?: number; travellerNoteFreeText?: boolean; showRefusalReason?: boolean; sendRiskLevel?: boolean; withheldDocuments?: { destination: string; documentType: string }[] | null };
export type ApprovalRule = 'not-allowed' | 'needs-approval' | 'at-once';
/** ADR-094. */
export type AfterApproval = { officerSuspend: ApprovalRule; officerReinstate: ApprovalRule; officerRevoke: ApprovalRule; supervisorSuspend: ApprovalRule; supervisorReinstate: ApprovalRule; supervisorRevoke: ApprovalRule };
/** ADR-093. */
export type Trips = { workflow?: string | null; autoClear?: boolean | null; askFines?: boolean; finesConnection?: string | null };
export type Choices = { workflows: { code: string; name: string; version: number; forTrips: boolean }[]; connections: { name: string; description: string | null }[]; documents: { code: string; label: Record<string, string> }[] };
export type SettingsBody = {
	branding?: Branding | null;
	caseHandling?: {
		defaultDueHours?: number | null;
		rfiDefaultDays: number;
		decisionReasons?: { code: string; outcome: 'grant' | 'refuse'; label: Record<string, string> }[] | null;
		timeZone?: string | null;
		/** Settings from before ADR-092; read only through claimMinutes(). */
		claimIdleHours?: number | null;
		claimIdleMinutes?: number | null;
		afterApproval?: AfterApproval | null;
		preselectGrantReason?: boolean;
		screeningWorkflow?: string | null;
		requestResponseDays?: number;
		legalBases?: { code: string; label: Record<string, string> }[] | null;
		statusReasons?: { code: string; actions: string[]; label: Record<string, string> }[] | null;
	} | null;
	evidence?: { minFaceMatchConfidence?: number | null } | null;
	applications?: Applications | null;
	trips?: Trips | null;
	risk?: RiskMatrix | null;
};
export type SettingsVersion = {
	id: string;
	versionNumber: number;
	name: string;
	description?: string | null;
	status: 'Draft' | 'AwaitingActivation' | 'Active' | 'Inactive';
	body: SettingsBody;
	createdBy: string;
	createdAt: string;
	submittedBy?: string | null;
	submittedAt?: string | null;
	activatedBy?: string | null;
	activatedAt?: string | null;
};

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requirePermission(locals, P.settingsManage);
	const [versions, retention, choices, legalBasis, products, carrierPolicy] = await Promise.all([
		api.call<SettingsVersion[]>(cookies, countryPath('/settings')).catch(onSessionEnd),
		// Governance settings stay in deployment configuration (agreed between countries); shown, not edited.
		can(account, P.reportsRead) ? api.call<{ categories: { category: 'case-content' | 'movement'; days: number | null }[] }>(cookies, countryPath('/retention')).catch(() => null) : null,
		// ADR-093: the workflows, connections and documents a setting can name.
		api.call<Choices>(cookies, countryPath('/settings/choices')).catch(() => ({ workflows: [], connections: [], documents: [] }) as Choices),
		// ADR-033 R3: the legal-basis register (moved here from the Products page, 21 Dec 2026).
		api.call<LegalBasisView>(cookies, countryPath('/legal-basis')).catch(() => null),
		can(account, P.productsManage) ? api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(() => [] as ProductVersionView[]) : ([] as ProductVersionView[]),
		// FR-CRE-012: what airlines are promised; saved and published on its own.
		can(account, P.verifiersManage) ? api.call<CarrierPolicySettings>(cookies, countryPath('/carrier-policy')).catch(() => null) : null
	]);
	const service = mainService(products);
	const live = service?.live ?? null;
	return { versions, retention, choices, legalBasis, me: account.id, service: live ? { id: live.id, name: live.name, version: live.versionNumber } : null, carrierPolicy };
};

const num = (v: FormDataEntryValue | null) => (v === null || String(v).trim() === '' ? null : Number(v));
const text = (v: FormDataEntryValue | null) => String(v ?? '').trim() || null;

/** ADR-077: the flag's own colours are not stored, so a later correction of the flag palette reaches the country. */
function colours(f: FormData) {
	const chosen = { primary: text(f.get('primary')), accent: text(f.get('accent')), sidebar: text(f.get('sidebar')) };
	const flag = flagOf(country);
	const same = (['primary', 'accent', 'sidebar'] as const).every((k) => chosen[k]?.toLowerCase() === flag[k]);
	return same ? { primary: null, accent: null, sidebar: null } : chosen;
}

function body(f: FormData): SettingsBody {
	return {
		branding: {
			title: text(f.get('title')),
			titleAr: text(f.get('titleAr')),
			slogan: text(f.get('slogan')),
			sloganAr: text(f.get('sloganAr')),
			...colours(f),
			loginBackdrop: text(f.get('loginBackdrop')),
			logo: text(f.get('logo'))
		},
		caseHandling: {
			defaultDueHours: num(f.get('defaultDueHours')),
			rfiDefaultDays: num(f.get('rfiDefaultDays')) ?? 14,
			decisionReasons: rows(f, 'decisionReasonsJson').map((r) => ({ code: r.code, outcome: r.uses[0] === 'grant' ? ('grant' as const) : ('refuse' as const), label: r.label })),
			// OP items 1, 7, 11, 13, 18, 22.
			timeZone: text(f.get('timeZone')),
			claimIdleHours: null,
			claimIdleMinutes: num(f.get('claimIdleMinutes')) ?? 0,
			afterApproval: Object.fromEntries(approvalRules.map((k) => [k, String(f.get(k) ?? '')])) as unknown as AfterApproval,
			preselectGrantReason: f.get('preselectGrantReason') === 'on',
			screeningWorkflow: text(f.get('screeningWorkflow')),
			requestResponseDays: num(f.get('requestResponseDays')) ?? 10,
			legalBases: rows(f, 'legalBasesJson').map((r) => ({ code: r.code, label: r.label })),
			statusReasons: rows(f, 'statusReasonsJson').map((r) => ({ code: r.code, actions: r.uses, label: r.label }))
		},
		evidence: { minFaceMatchConfidence: num(f.get('minFaceMatchConfidence')) },
		applications: {
			acceptNonMemberNationals: f.get('acceptNonMemberNationals') === 'on',
			// ADR-051 decision 3: days after a refusal before this country can be asked again in an amendment.
			reapplyAfterDays: num(f.get('reapplyAfterDays')) ?? 0,
			acceptPartiallyVerified: f.get('acceptPartiallyVerified') === 'on',
			trustOtherConfirmations: f.get('trustOtherConfirmations') === 'on',
			minimumAge: num(f.get('minimumAge')) ?? 18,
			minimumPassportValidityMonths: num(f.get('minimumPassportValidityMonths')) ?? 6,
			chipPassportRequired: f.get('chipPassportRequired') === 'on',
			clearanceWindowHours: num(f.get('clearanceWindowHours')) ?? 168,
			travellerNoteFreeText: f.get('travellerNoteFreeText') === 'on',
			showRefusalReason: f.get('showRefusalReason') === 'on',
			sendRiskLevel: f.get('sendRiskLevel') === 'on',
			// ADR-063 (walkthrough item 12): exceptions only; every other type asked for is sent.
			withheldDocuments: json<{ destination: string; documentType: string }[]>(f, 'withheldJson') ?? []
		},
		trips: {
			workflow: text(f.get('tripWorkflow')),
			autoClear: f.get('autoClear') === 'service' ? null : f.get('autoClear') === 'yes',
			askFines: f.get('askFines') === 'on',
			finesConnection: text(f.get('finesConnection'))
		},
		risk: json<RiskMatrix>(f, 'riskJson')
	};
}

const approvalRules = ['officerSuspend', 'officerReinstate', 'officerRevoke', 'supervisorSuspend', 'supervisorReinstate', 'supervisorRevoke'] as const;

function json<T>(f: FormData, name: string): T | null {
	try {
		return JSON.parse(String(f.get(name) ?? '')) as T;
	} catch {
		return null;
	}
}

/** The rows of a list the country keeps; empty labels are dropped, so the node keeps only the languages given. */
const rows = (f: FormData, name: string) =>
	(json<LabelRow[]>(f, name) ?? []).map((r) => ({ code: r.code.trim(), uses: r.uses, label: Object.fromEntries(Object.entries(r.label).map(([k, v]) => [k, String(v ?? '').trim()]).filter(([, v]) => v)) }));

async function call(cookies: Parameters<typeof api.call>[0], path: string, init: RequestInit, done: string) {
	try {
		const result = await api.call<SettingsVersion>(cookies, countryPath(path), init);
		return { done, selected: result?.id ?? null };
	} catch (e) {
		return fail(400, { error: message(e) });
	}
}

export const actions: Actions = {
	save: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		const id = String(f.get('id') ?? '');
		const payload = JSON.stringify({ name: String(f.get('name') ?? '').trim(), description: text(f.get('description')), body: body(f) });
		const t = i18n(locals.locale).t;
		return id
			? call(cookies, `/settings/${id}`, { method: 'PUT', body: payload }, t('set.done.saved'))
			: call(cookies, '/settings', { method: 'POST', body: payload }, t('set.done.created'));
	},
	submit: async ({ request, cookies, locals }) => call(cookies, `/settings/${(await request.formData()).get('id')}/submit`, { method: 'POST' }, i18n(locals.locale).t('set.done.submitted')),
	activate: async ({ request, cookies, locals }) => call(cookies, `/settings/${(await request.formData()).get('id')}/activate`, { method: 'POST' }, i18n(locals.locale).t('set.done.activated')),
	duplicate: async ({ request, cookies, locals }) => call(cookies, `/settings/${(await request.formData()).get('id')}/duplicate`, { method: 'POST' }, i18n(locals.locale).t('set.done.duplicated')),
	return: async ({ request, cookies, locals }) => {
		const f = await request.formData();
		return call(cookies, `/settings/${f.get('id')}/return`, { method: 'POST', body: JSON.stringify({ reason: String(f.get('reason') ?? '').trim() }) }, i18n(locals.locale).t('prod.done.returned'));
	},
	carrierPolicy: async ({ request, cookies, locals }) => {
		requirePermission(locals, P.verifiersManage);
		const f = await request.formData();
		try {
			const saved = await api.call<{ version: number }>(cookies, countryPath('/carrier-policy'), {
				method: 'POST',
				body: JSON.stringify({ availabilityTargetPercent: Number(f.get('availabilityTargetPercent')), fallback: String(f.get('fallback') ?? ''), instructions: String(f.get('instructions') ?? ''), contact: String(f.get('contact') ?? '') })
			});
			return { done: i18n(locals.locale).t('carrier.done', { version: saved.version }), selected: null };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
