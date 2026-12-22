import { countryName, direction, formatters, translator, type Locale } from '@vnti/ui/i18n';
import { uiAr, uiEn } from '@vnti/ui/messages';
import { ar } from './messages/ar.js';
import { en } from './messages/en.js';

/** Text and formatting for one request's locale. */
export function i18n(locale: Locale) {
	const t = translator({ en: { ...uiEn, ...en }, ar: { ...uiAr, ...ar } }, locale);
	return {
		locale,
		dir: direction(locale),
		t,
		f: formatters(locale),
		country: countryName(locale),
		status: (value: string | null | undefined) => {
			const key = `status.${value ?? ''}`;
			const text = t(key);
			return text === key ? (value ?? '') : text;
		}
	};
}
