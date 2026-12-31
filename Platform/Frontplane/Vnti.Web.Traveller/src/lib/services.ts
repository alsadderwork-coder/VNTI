import { pick } from '@vnti/ui/content-languages';
import type { AttachmentRequirement, CatalogueItem, FeeLineDefinition, LocalText } from './types.js';

export { pick };

/** ADR-040 helpers shared by the service page and the apply page. */
/** Text in the reader's language, else the service's default language. */
export const text = (value: LocalText | null | undefined, language: string, defaultLanguage?: string | null) => pick(value, language, defaultLanguage || 'en') ?? '';

export const defaultLanguageOf = (item: CatalogueItem) => item.publication.defaultLanguage || 'en';

export const feeLabel = (fee: FeeLineDefinition, language: string) => fee.labels?.[language] || fee.label;

export const serviceKey = (item: Pick<CatalogueItem, 'destination' | 'productCode'>) => `${item.destination}:${item.productCode}`;

/** The traveller's indicative total: government lines that apply, less exemptions, plus the platform fee. */
export function indicativeTotal(item: Pick<CatalogueItem, 'publication'>, expedited: boolean, nationality?: string | null) {
	const p = item.publication;
	// ADR-059: a country that takes no payment charges nothing, and the platform fee rides only on a fee that is due.
	if (p.paymentRequired === false) return 0;
	const lines = p.fees.filter((f) => (f.appliesWhen === 'always' || (expedited && f.appliesWhen === 'expedited')) && !(nationality && f.exemptNationalities?.includes(nationality)));
	const platform = p.platformFee ? (expedited && p.platformFee.expeditedAmount !== null ? p.platformFee.expeditedAmount : p.platformFee.amount) : 0;
	const own = lines.reduce((sum, f) => sum + f.amount, 0);
	return own > 0 ? own + platform : 0;
}

export const ALL_TYPES = ['application/pdf', 'image/jpeg', 'image/png'];

export const accepts = (r: AttachmentRequirement) => (r.mediaTypes?.length ? r.mediaTypes : ALL_TYPES);

export const typeNames = (r: AttachmentRequirement) => accepts(r).map((t) => (t === 'application/pdf' ? 'PDF' : t === 'image/png' ? 'PNG' : 'JPEG')).join(', ');

/** The destinations of a catalogue with their services and the lowest indicative total, in the order of their names. */
export function byDestination(catalogue: CatalogueItem[], country: (code: string) => string, locale: string) {
	const codes = [...new Set(catalogue.map((c) => c.destination))];
	return codes
		.map((code) => {
			const services = catalogue.filter((c) => c.destination === code);
			const cheapest = services.reduce((a, b) => (indicativeTotal(b, false) < indicativeTotal(a, false) ? b : a));
			return { code, name: country(code), services, from: { amount: indicativeTotal(cheapest, false), currency: cheapest.publication.currency } };
		})
		.sort((a, b) => a.name.localeCompare(b.name, locale));
}

/** Every language a service's content is written in, its default first. */
export function contentLanguagesOf(item: CatalogueItem): string[] {
	const found = new Set<string>([defaultLanguageOf(item)]);
	const c = item.publication.content ?? {};
	[c.summary, c.eligibility, c.howToApply, c.processing].forEach((v) => Object.keys(v ?? {}).forEach((k) => found.add(k)));
	return [...found];
}
