/** Service content, documents, entries and fee breakdown (ADR-040). Mirrors the node's contracts. */

export interface LocalText {
	en: string;
	ar?: string | null;
}

export interface FaqItem {
	question: LocalText;
	answer: LocalText;
}

export interface ServiceContent {
	summary?: LocalText | null;
	eligibility?: LocalText | null;
	howToApply?: LocalText | null;
	processing?: LocalText | null;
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
	labelAr?: string | null;
	description?: string | null;
}

/** The parts of a product definition the services editor changes; everything else is kept as it is. */
export interface ServiceDefinition {
	description: string;
	currency: string;
	fees: FeeLine[];
	validityDays: number;
	maxStayDays: number;
	expediteAvailable: boolean;
	maxEntries?: number | null;
	content?: ServiceContent | null;
	attachments?: AttachmentRequirement[] | null;
	[key: string]: unknown;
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
	labelAr: string | null;
	description: string | null;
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

export const text = (value: LocalText | null | undefined, locale: string) => (locale === 'ar' && value?.ar ? value.ar : (value?.en ?? ''));

/** Drops empty optional text so the node does not see blank sections. */
export function tidy(definition: ServiceDefinition): ServiceDefinition {
	const keep = (t?: LocalText | null) => (t && t.en.trim() ? { en: t.en.trim(), ar: t.ar?.trim() || null } : null);
	const c = definition.content ?? {};
	const faq = (c.faq ?? []).filter((q) => q.question.en.trim() && q.answer.en.trim()).map((q) => ({ question: keep(q.question)!, answer: keep(q.answer)! }));
	const content: ServiceContent = { summary: keep(c.summary), eligibility: keep(c.eligibility), howToApply: keep(c.howToApply), processing: keep(c.processing), faq: faq.length ? faq : null };
	const empty = Object.values(content).every((v) => v === null);
	return {
		...definition,
		content: empty ? null : content,
		attachments: definition.attachments?.length
			? definition.attachments.map((a) => ({ ...a, code: a.code.trim(), label: keep(a.label) ?? { en: a.code, ar: null }, hint: keep(a.hint), mediaTypes: a.mediaTypes?.length ? a.mediaTypes : null }))
			: null,
		maxEntries: definition.maxEntries ? Number(definition.maxEntries) : null,
		fees: definition.fees.map((f) => ({
			...f,
			amount: Number(f.amount),
			taxRatePercent: f.taxRatePercent === null || f.taxRatePercent === undefined || (f.taxRatePercent as unknown) === '' ? null : Number(f.taxRatePercent),
			labelAr: f.labelAr?.trim() || null,
			description: f.description?.trim() || null,
			exemptNationalities: f.exemptNationalities?.length ? f.exemptNationalities : null
		}))
	};
}
