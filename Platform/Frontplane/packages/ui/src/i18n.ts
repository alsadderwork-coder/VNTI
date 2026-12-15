/**
 * Minimal localisation for the VNTI portals (FR-NOT-006, SRS 13.5): English and Arabic at pilot,
 * right-to-left layout for Arabic, and Intl formatting. Keys are stable identifiers; text is never
 * used as an identifier. A new language is a new dictionary that satisfies the English key set.
 */
export const locales = ['en', 'ar'] as const;
export type Locale = (typeof locales)[number];
export const defaultLocale: Locale = 'en';
export const localeCookie = 'vnti_locale';

export const localeNames: Record<Locale, string> = { en: 'English', ar: 'العربية' };

export function isLocale(value: unknown): value is Locale {
	return typeof value === 'string' && (locales as readonly string[]).includes(value);
}

/** The cookie wins; otherwise the first supported language in Accept-Language; otherwise English. */
export function resolveLocale(cookie: string | null | undefined, acceptLanguage: string | null | undefined): Locale {
	if (isLocale(cookie)) return cookie;
	for (const part of (acceptLanguage ?? '').split(',')) {
		const tag = part.split(';')[0].trim().toLowerCase().split('-')[0];
		if (isLocale(tag)) return tag;
	}
	return defaultLocale;
}

export const direction = (locale: Locale): 'ltr' | 'rtl' => (locale === 'ar' ? 'rtl' : 'ltr');

export type Dictionary = Record<string, string>;

/** Returns t(key, params): {name} placeholders are replaced; a missing key falls back to English, then to the key. */
export function translator<D extends Dictionary>(dictionaries: { en: D } & Record<Locale, Partial<D>>, locale: Locale) {
	const primary: Partial<Dictionary> = dictionaries[locale] ?? dictionaries.en;
	const fallback: Dictionary = dictionaries.en;
	return (key: string, params?: Record<string, string | number>) => {
		const text = primary[key] ?? fallback[key] ?? key;
		return params ? text.replace(/\{(\w+)\}/g, (_, name: string) => String(params[name] ?? `{${name}}`)) : text;
	};
}

// Western digits in Arabic too, so that document numbers, amounts and dates read the same as on the
// travel document and the payment page (a pilot choice; a deployment can change it here).
const intlLocale = (locale: Locale) => (locale === 'ar' ? 'ar-u-nu-latn' : 'en-GB');

export function formatters(locale: Locale, timeZone?: string) {
	const tag = intlLocale(locale);
	return {
		date: (value: string | Date | null | undefined) => (value ? new Intl.DateTimeFormat(tag, { dateStyle: 'medium', timeZone }).format(new Date(value)) : ''),
		dateTime: (value: string | Date | null | undefined) =>
			value ? new Intl.DateTimeFormat(tag, { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(new Date(value)) : '',
		number: (value: number | null | undefined) => (value === null || value === undefined ? '' : new Intl.NumberFormat(tag).format(value)),
		money: (value: number, currency: string) => new Intl.NumberFormat(tag, { style: 'currency', currency, currencyDisplay: 'code' }).format(value)
	};
}
