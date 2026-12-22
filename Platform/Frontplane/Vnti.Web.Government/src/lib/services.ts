/** Service content, documents, entries and fee breakdown (ADR-040). Mirrors the node's contracts. */

import { isBlankDoc, type LocalText, type RichDoc, type RichText } from '@vnti/ui/content-languages';
export type { LocalText, RichDoc, RichText };

export interface FaqItem {
	question: LocalText;
	answer: RichText;
}

export interface ServiceContent {
	summary?: LocalText | null;
	eligibility?: RichText | null;
	howToApply?: RichText | null;
	processing?: RichText | null;
	faq?: FaqItem[] | null;
}

export interface AttachmentRequirement {
	code: string;
	label: LocalText;
	hint?: LocalText | null;
	required: boolean;
	mediaTypes?: string[] | null;
	maxSizeKb: number;
}

export interface FeeLine {
	code: string;
	label: string;
	amount: number;
	appliesWhen: 'always' | 'expedited';
	recipient?: string | null;
	accountCode?: string | null;
	taxRatePercent?: number | null;
	exemptNationalities?: string[] | null;
	/** Translations of the label; `label` is the default language's. */
	labels?: LocalText | null;
	description?: LocalText | null;
}

/** The parts of a product definition the services editor changes; everything else is kept as it is. */
/** ADR-042: a question; choice questions take a code from one of the service's lookups. */
export interface Question {
	id: string;
	label: string;
	kind: 'text' | 'number' | 'date' | 'choice';
	required: boolean;
	labels?: LocalText | null;
	hint?: LocalText | null;
	lookup?: string | null;
}

export interface LookupOption {
	code: string;
	label: LocalText;
}

export interface ServiceDefinition {
	description: string;
	currency: string;
	fees: FeeLine[];
	questions?: Question[];
	lookups?: Record<string, LookupOption[]> | null;
	validityDays: number;
	maxStayDays: number;
	expediteAvailable: boolean;
	maxEntries?: number | null;
	content?: ServiceContent | null;
	attachments?: AttachmentRequirement[] | null;
	defaultLanguage?: string | null;
	/** ADR-059: forms per applicant nationality (codes of the forms library); none listed means the form is for everyone else. */
	forms?: { code: string; nationalities?: string[] | null }[] | null;
	/** ADR-059: false when adding this country to an application costs nothing. */
	paymentRequired?: boolean | null;
	/** ADR-074: entry rights (this country's own visa, issued by its eVisa system) sold at trip time to the listed nationalities. */
	entryTypes?: EntryType[] | null;
	[key: string]: unknown;
}

/** ADR-074: one entry type. Entries empty = unlimited; valid days empty = until the pre-clearance expires. */
export interface EntryType {
	code: string;
	label: LocalText;
	nationalities: string[];
	fee: number;
	entries?: number | null;
	stayDays: number;
	validDays?: number | null;
	description?: LocalText | null;
}

export interface FeeLineQuote {
	code: string;
	label: string;
	amount: number;
	recipient?: string | null;
	exempted: boolean;
	taxRatePercent?: number | null;
}

export interface FeeQuote {
	currency: string;
	lines: FeeLineQuote[];
	total: number;
}

export interface FeeBreakdownLine {
	code: string;
	label: string;
	labels: LocalText | null;
	description: LocalText | null;
	amount: number;
	appliesWhen: string;
	recipient: string;
	taxRatePercent: number | null;
	taxIncluded: number;
	exemptNationalities: string[];
	accountCode: string | null;
}

export interface FeeBreakdown {
	versionId: string;
	productCode: string;
	name: string;
	versionNumber: number;
	status: string;
	currency: string;
	lines: FeeBreakdownLine[];
	platformLine: FeeBreakdownLine | null;
	platformExpeditedAmount: number | null;
	platformNotApplied: string | null;
	standard: FeeQuote;
	expedited: FeeQuote | null;
	maxEntries: number | null;
	validityDays: number;
	maxStayDays: number;
}

export const MEDIA_TYPES = [
	{ value: 'application/pdf', label: 'PDF' },
	{ value: 'image/jpeg', label: 'JPEG' },
	{ value: 'image/png', label: 'PNG' }
] as const;

/** Every content language a definition uses, the default language first. */
export function contentLanguages(d: ServiceDefinition): string[] {
	const found = new Set<string>([d.defaultLanguage || 'en']);
	const add = (v?: Record<string, unknown> | null) => Object.keys(v ?? {}).forEach((k) => found.add(k));
	const c = d.content ?? {};
	[c.summary, c.eligibility, c.howToApply, c.processing].forEach(add);
	(c.faq ?? []).forEach((q) => (add(q.question), add(q.answer)));
	(d.attachments ?? []).forEach((a) => (add(a.label), add(a.hint)));
	d.fees.forEach((f) => (add(f.labels), add(f.description)));
	(d.questions ?? []).forEach((q) => (add(q.labels), add(q.hint)));
	Object.values(d.lookups ?? {}).forEach((options) => options.forEach((o) => add(o.label)));
	return [...found];
}

/** Drops empty languages and sections so the node sees only what was written. */
export function tidy(definition: ServiceDefinition): ServiceDefinition {
	const plain = (t?: LocalText | null) => {
		const kept = Object.fromEntries(Object.entries(t ?? {}).map(([k, v]) => [k, (v ?? '').trim()]).filter(([, v]) => v));
		return Object.keys(kept).length ? kept : null;
	};
	const rich = (t?: RichText | null) => {
		const kept = Object.fromEntries(Object.entries(t ?? {}).filter(([, v]) => v && !isBlankDoc(v)));
		return Object.keys(kept).length ? kept : null;
	};
	const c = definition.content ?? {};
	const faq = (c.faq ?? []).map((q) => ({ question: plain(q.question), answer: rich(q.answer) })).filter((q) => q.question && q.answer) as FaqItem[];
	const content: ServiceContent = { summary: plain(c.summary), eligibility: rich(c.eligibility), howToApply: rich(c.howToApply), processing: rich(c.processing), faq: faq.length ? faq : null };
	const empty = Object.values(content).every((v) => v === null);
	return {
		...definition,
		defaultLanguage: definition.defaultLanguage && definition.defaultLanguage !== 'en' ? definition.defaultLanguage : null,
		content: empty ? null : content,
		attachments: definition.attachments?.length
			? definition.attachments.map((a) => ({ ...a, code: a.code.trim(), label: plain(a.label) ?? { [definition.defaultLanguage || 'en']: a.code }, hint: plain(a.hint), mediaTypes: a.mediaTypes?.length ? a.mediaTypes : null }))
			: null,
		maxEntries: definition.maxEntries ? Number(definition.maxEntries) : null,
		// ADR-059: the design names forms by code; the node copies the layout in when the version is submitted.
		forms: definition.forms?.length
			? definition.forms.map((f) => {
					const nationalities = [...new Set((f.nationalities ?? []).map((n) => n.trim().toUpperCase()).filter(Boolean))];
					return { code: f.code, nationalities: nationalities.length ? nationalities : null };
				})
			: null,
		paymentRequired: definition.paymentRequired === false ? false : null,
		entryTypes: definition.entryTypes?.length
			? definition.entryTypes.map((e) => ({
					code: e.code.trim(),
					label: plain(e.label) ?? { [definition.defaultLanguage || 'en']: e.code },
					nationalities: [...new Set((e.nationalities ?? []).map((n) => n.trim().toUpperCase()).filter(Boolean))],
					fee: Number(e.fee) || 0,
					entries: e.entries === null || e.entries === undefined || (e.entries as unknown) === '' ? null : Number(e.entries),
					stayDays: Number(e.stayDays) || 30,
					validDays: e.validDays === null || e.validDays === undefined || (e.validDays as unknown) === '' ? null : Number(e.validDays),
					description: plain(e.description)
				}))
			: null,
		questions: (definition.questions ?? []).map((q) => ({ ...q, id: q.id.trim(), labels: plain(q.labels), hint: plain(q.hint), lookup: q.kind === 'choice' ? q.lookup || null : null })),
		lookups: Object.keys(definition.lookups ?? {}).length
			? Object.fromEntries(Object.entries(definition.lookups ?? {}).map(([k, options]) => [k.trim(), options.map((o) => ({ code: o.code.trim(), label: plain(o.label) ?? { [definition.defaultLanguage || 'en']: o.code } }))]))
			: null,
		fees: definition.fees.map((f) => ({
			...f,
			amount: Number(f.amount),
			taxRatePercent: f.taxRatePercent === null || f.taxRatePercent === undefined || (f.taxRatePercent as unknown) === '' ? null : Number(f.taxRatePercent),
			labels: plain(f.labels),
			description: plain(f.description),
			exemptNationalities: f.exemptNationalities?.length ? f.exemptNationalities : null
		}))
	};
}

export { pick } from '@vnti/ui/content-languages';
