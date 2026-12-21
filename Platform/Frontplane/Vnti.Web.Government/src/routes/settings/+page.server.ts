import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P, can } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { LegalBasisView } from '#lib/types.js';
import type { Catalogue } from '#lib/designer/types.js';
import type { RiskMatrix } from '#lib/settings/RiskMatrixEditor.svelte';
import type { Actions, PageServerLoad } from './$types';

export type Branding = { title?: string | null; titleAr?: string | null; slogan?: string | null; sloganAr?: string | null; primary?: string | null; accent?: string | null; sidebar?: string | null; loginBackdrop?: string | null; logo?: string | null };
export type Applications = { acceptNonMemberNationals: boolean; paymentMode: 'perCountry' | 'single'; cardIssue: 'automatic' | 'onRequest'; exchangeRates?: Record<string, number> | null; reapplyAfterDays?: number; acceptPartiallyVerified?: boolean; trustOtherConfirmations?: boolean; minimumAge?: number; minimumPassportValidityMonths?: number; chipPassportRequired?: boolean; clearanceWindowHours?: number; travellerNoteFreeText?: boolean; withheldDocuments?: { destination: string; documentType: string }[] | null };
export type SettingsBody = {
	branding?: Branding | null;
	caseHandling?: {
		defaultDueHours?: number | null;
		rfiDefaultDays: number;
		decisionReasons?: { code: string; outcome: 'grant' | 'refuse'; label: Record<string, string> }[] | null;
		timeZone?: string | null;
		claimIdleHours?: number | null;
		screeningWorkflow?: string | null;
		requestResponseDays?: number;
		legalBases?: { code: string; label: Record<string, string> }[] | null;
		statusReasons?: { code: string; actions: string[]; label: Record<string, string> }[] | null;
	} | null;
	evidence?: { minFaceMatchConfidence?: number | null } | null;
	applications?: Applications | null;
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
	const [versions, retention, catalogue, blocks, legalBasis] = await Promise.all([
		api.call<SettingsVersion[]>(cookies, countryPath('/settings')).catch(onSessionEnd),
		// Governance settings stay in deployment configuration (agreed between countries); shown, not edited.
		can(account, P.reportsRead) ? api.call<Record<string, unknown>>(cookies, countryPath('/retention')).catch(() => null) : null,
		// ADR-049: the facts risk criteria can read are the workflow's condition facts.
		api.call<Catalogue>(cookies, countryPath('/workflow/catalogue')).catch(() => null),
		// OP item 11: published blocks a country may choose as its screening workflow.
		api.call<{ code: string; name: string; status: string; versionNumber: number }[]>(cookies, countryPath('/workflow/blocks')).catch(() => []),
		// ADR-033 R3: the legal-basis register (moved here from the Products page, 21 Dec 2026).
		api.call<LegalBasisView>(cookies, countryPath('/legal-basis')).catch(() => null)
	]);
	const screeningChoices = [...new Map(blocks.filter((b) => b.status === 'Published').map((b) => [b.code, b.name])).entries()];
	return { versions, retention, catalogue, screeningChoices, legalBasis, me: account.id };
};

const num = (v: FormDataEntryValue | null) => (v === null || String(v).trim() === '' ? null : Number(v));
const text = (v: FormDataEntryValue | null) => String(v ?? '').trim() || null;

function body(f: FormData): SettingsBody {
	return {
		branding: {
			title: text(f.get('title')),
			titleAr: text(f.get('titleAr')),
			slogan: text(f.get('slogan')),
			sloganAr: text(f.get('sloganAr')),
			primary: text(f.get('primary')),
			accent: text(f.get('accent')),
			sidebar: text(f.get('sidebar')),
			loginBackdrop: text(f.get('loginBackdrop')),
			logo: text(f.get('logo'))
		},
		caseHandling: {
			defaultDueHours: num(f.get('defaultDueHours')),
			rfiDefaultDays: num(f.get('rfiDefaultDays')) ?? 14,
			decisionReasons: reasonList(String(f.get('decisionReasonsJson') ?? '')),
			// OP items 1, 7, 11, 13, 18, 22.
			timeZone: text(f.get('timeZone')),
			claimIdleHours: num(f.get('claimIdleHours')),
			screeningWorkflow: text(f.get('screeningWorkflow')),
			requestResponseDays: num(f.get('requestResponseDays')) ?? 10,
			legalBases: lines(String(f.get('legalBases') ?? '')).map(([code, en, ar]) => ({ code, label: labels(en, ar) })),
			statusReasons: lines(String(f.get('statusReasons') ?? '')).map(([code, actions, en, ar]) => ({ code, actions: (actions ?? '').split(',').map((a) => a.trim()).filter(Boolean), label: labels(en, ar) }))
		},
		evidence: { minFaceMatchConfidence: num(f.get('minFaceMatchConfidence')) },
		applications: {
			acceptNonMemberNationals: f.get('acceptNonMemberNationals') === 'on',
			paymentMode: f.get('paymentMode') === 'single' ? 'single' : 'perCountry',
			cardIssue: f.get('cardIssue') === 'onRequest' ? 'onRequest' : 'automatic',
			exchangeRates: rates(String(f.get('exchangeRates') ?? '')),
			// ADR-051 decision 3: days after a refusal before this country can be asked again in an amendment.
			reapplyAfterDays: num(f.get('reapplyAfterDays')) ?? 0,
			acceptPartiallyVerified: f.get('acceptPartiallyVerified') === 'on',
			trustOtherConfirmations: f.get('trustOtherConfirmations') === 'on',
			minimumAge: num(f.get('minimumAge')) ?? 18,
			minimumPassportValidityMonths: num(f.get('minimumPassportValidityMonths')) ?? 6,
			chipPassportRequired: f.get('chipPassportRequired') === 'on',
			clearanceWindowHours: num(f.get('clearanceWindowHours')) ?? 24,
			travellerNoteFreeText: f.get('travellerNoteFreeText') === 'on',
			// ADR-063 (walkthrough item 12): exceptions only, "CC:type" per line; every other type asked for is sent.
			withheldDocuments: String(f.get('withheldDocuments') ?? '')
				.split(/\r?\n/)
				.map((l) => l.trim())
				.filter(Boolean)
				.map((l) => {
					const [destination, documentType] = l.split(':').map((x) => x.trim());
					return { destination: (destination ?? '').toUpperCase(), documentType: (documentType ?? '').toLowerCase() };
				})
		},
		risk: risk(String(f.get('riskJson') ?? ''))
	};
}

/** "code | ... " per line, split on "|"; the node validates codes and labels. */
function lines(text: string): string[][] {
	return text
		.split(/\r?\n/)
		.map((l) => l.trim())
		.filter(Boolean)
		.map((l) => l.split('|').map((x) => x.trim()));
}

const labels = (en?: string, ar?: string) => Object.fromEntries([['en', en ?? ''], ['ar', ar ?? '']].filter(([, v]) => v));

/** "JMD=0.0064" per line; the node validates codes and ranges. */
function rates(text: string): Record<string, number> | null {
	const pairs = text
		.split(/\r?\n/)
		.map((l) => l.trim())
		.filter(Boolean)
		.map((l) => l.split('=').map((x) => x.trim()));
	return pairs.length === 0 ? null : Object.fromEntries(pairs.map(([code, rate]) => [code.toUpperCase(), Number(rate)]));
}

/** ADR-063: the decision reason list; empty labels are dropped so the node keeps only the languages given. */
function reasonList(json: string): NonNullable<NonNullable<SettingsBody['caseHandling']>['decisionReasons']> | null {
	if (!json) return null;
	try {
		const list = JSON.parse(json) as { code: string; outcome: 'grant' | 'refuse'; label: Record<string, string> }[];
		return list.map((r) => ({ code: r.code.trim(), outcome: r.outcome, label: Object.fromEntries(Object.entries(r.label).map(([k, v]) => [k, String(v ?? '').trim()]).filter(([, v]) => v)) }));
	} catch {
		return null;
	}
}

function risk(json: string): RiskMatrix | null {
	if (!json) return null;
	try {
		return JSON.parse(json) as RiskMatrix;
	} catch {
		return null;
	}
}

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
	}
};
