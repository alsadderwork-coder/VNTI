// ADR-073: the shared traveller home page content the operator publishes (texts keyed by language, English required).
export type LocalText = Record<string, string>;

export interface SharedNotice {
	title?: LocalText | null;
	text?: LocalText | null;
	level: 'info' | 'warning';
}

export interface SharedContent {
	hero?: { title?: LocalText | null; subtitle?: LocalText | null } | null;
	steps?: { title?: LocalText | null; text?: LocalText | null }[] | null;
	questions?: { question?: LocalText | null; answer?: LocalText | null }[] | null;
	notices?: SharedNotice[] | null;
	potentialCountries?: unknown;
}

export interface SharedContentView {
	version: number;
	publishedAt?: string;
	content: SharedContent;
}

/** The text in the page language, else English, else the first one given. */
export function local(text: LocalText | null | undefined, locale: string): string {
	if (!text) return '';
	return text[locale] || text.en || Object.values(text)[0] || '';
}
