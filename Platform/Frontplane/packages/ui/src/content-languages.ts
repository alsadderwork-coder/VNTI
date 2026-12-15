/**
 * Content languages (ADR-040 amendment). Service content may be written in any number of languages, keyed by an
 * ISO 639 code with an optional region. The portals' own interface stays in its supported locales; content is shown
 * in the reader's language when the destination wrote it, otherwise in the service's default language.
 */
export type LocalText = Record<string, string>;
export interface RichNode {
	type: string;
	attrs?: Record<string, unknown> | null;
	content?: RichNode[];
	text?: string;
	marks?: { type: string; attrs?: Record<string, unknown> | null }[];
}
export type RichDoc = RichNode & { type: 'doc' };
export type RichText = Record<string, RichDoc>;

/** Languages offered in the editor; any valid code can still arrive from another country's publication. */
export const COMMON_LANGUAGES = ['en', 'ar', 'fr', 'es', 'pt', 'nl', 'ht', 'zh', 'hi', 'ru', 'de', 'it', 'tr', 'ur', 'fa', 'sw', 'pap', 'srn'];

const RTL = new Set(['ar', 'fa', 'he', 'ur', 'ps', 'yi', 'dv', 'ckb']);

export const isRtl = (language: string) => RTL.has(language.split('-')[0]);
export const dirOf = (language: string): 'rtl' | 'ltr' => (isRtl(language) ? 'rtl' : 'ltr');
export const isLanguageTag = (tag: string) => /^[a-z]{2,3}(-[A-Z]{2})?$/.test(tag);

/** A language's name in the reader's interface language, e.g. "French" or "الفرنسية". */
export function languageName(language: string, uiLocale: string) {
	try {
		return new Intl.DisplayNames([uiLocale], { type: 'language' }).of(language) ?? language;
	} catch {
		return language;
	}
}

/** The value in the reader's language, else the default language, else any. */
export function pick<T>(values: Record<string, T> | null | undefined, language: string, defaultLanguage = 'en'): T | undefined {
	if (!values) return undefined;
	return values[language] ?? values[defaultLanguage] ?? Object.values(values)[0];
}

/** The language a value is shown in, for lang and dir attributes. */
export function pickedLanguage(values: Record<string, unknown> | null | undefined, language: string, defaultLanguage = 'en') {
	if (!values) return defaultLanguage;
	return language in values ? language : defaultLanguage in values ? defaultLanguage : (Object.keys(values)[0] ?? defaultLanguage);
}

export function plainText(node: RichNode | null | undefined): string {
	if (!node) return '';
	const own = node.text ?? '';
	const inner = (node.content ?? []).map(plainText).join(node.type === 'doc' || node.type.endsWith('List') ? '\n' : '');
	return own + inner;
}

export const isBlankDoc = (doc: RichDoc | null | undefined) => plainText(doc).trim().length === 0;

export const safeHref = (href: unknown) => (typeof href === 'string' && /^(https:\/\/|mailto:)/i.test(href) && href.length <= 500 ? href : null);
