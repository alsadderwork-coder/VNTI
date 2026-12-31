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
// A value in the other script, such as a name in Latin letters inside an Arabic sentence, is isolated. Otherwise it
// pulls the numbers and punctuation after it along: a name before a date would split the date.
function isolated(value: string | number, locale: Locale): string {
	const text = String(value);
	return (locale === 'ar' ? /\p{Script=Latin}/u : /[\p{Script=Arabic}\p{Script=Hebrew}]/u).test(text) ? `\u2068${text}\u2069` : text;
}

export function translator<D extends Dictionary>(dictionaries: { en: D } & Record<Locale, Partial<D>>, locale: Locale) {
	const primary: Partial<Dictionary> = dictionaries[locale] ?? dictionaries.en;
	const fallback: Dictionary = dictionaries.en;
	return (key: string, params?: Record<string, string | number>) => {
		const text = primary[key] ?? fallback[key] ?? key;
		return params ? text.replace(/\{(\w+)\}/g, (_, name: string) => (params[name] === undefined || params[name] === null ? `{${name}}` : isolated(params[name], locale))) : text;
	};
}

/** A country's name from its ISO code, in the reader's language; anything else is returned as it is. */
export function countryName(locale: Locale) {
	const names = new Intl.DisplayNames([locale === 'en' ? 'en-GB' : locale], { type: 'region' });
	return (code: string) => (/^[A-Z]{2}$/.test(code) ? (names.of(code) ?? code).replace(' & ', ' and ') : code);
}

// Western digits in Arabic too, so that document numbers, amounts and dates read the same as on the
// travel document and the payment page (a pilot choice; a deployment can change it here).
const intlLocale = (locale: Locale) => (locale === 'ar' ? 'ar-u-nu-latn' : 'en-GB');

// A date stays on one line; in a narrow column only the time may move to the next one.
const together = (date: string) => date.replace(/ (?=[^,،]*[,،])/g, '\u00a0');

export function formatters(locale: Locale, timeZone?: string) {
	const tag = intlLocale(locale);
	// An Arabic date holds direction marks between its numbers. Inside left-to-right text, such as the travel card,
	// they would put the year next to the day, so the date is isolated as right-to-left wherever it stands.
	const own = (date: string) => (locale === 'ar' ? `\u2067${date}\u2069` : date);
	return {
		// A calendar date without a time (a passport's expiry, a birth date) is the same day in every time zone.
		date: (value: string | Date | null | undefined) => (value ? own(new Intl.DateTimeFormat(tag, { dateStyle: 'medium', timeZone: typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value) ? 'UTC' : timeZone }).format(new Date(value)).replaceAll(' ', '\u00a0')) : ''),
		// The last day of something (an approval, a card, a passport), kept as the end of that day in UTC: the same day everywhere (ADR-098).
		endDate: (value: string | null | undefined) => (value ? own(new Intl.DateTimeFormat(tag, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(value)).replaceAll(' ', '\u00a0')) : ''),
		// Two calendar days as one text, such as "1 to 11 Jan 2027" in the way the language writes it.
		days: (from: string, to: string) => own(new Intl.DateTimeFormat(tag, { dateStyle: 'medium', timeZone: 'UTC' }).formatRange(new Date(from), new Date(to))),
		dateTime: (value: string | Date | null | undefined) =>
			value ? own(together(new Intl.DateTimeFormat(tag, { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(new Date(value)))) : '',
		number: (value: number | null | undefined) => (value === null || value === undefined ? '' : new Intl.NumberFormat(tag).format(value)),
		money: (value: number, currency: string) => new Intl.NumberFormat(tag, { style: 'currency', currency, currencyDisplay: 'code' }).format(value)
	};
}
