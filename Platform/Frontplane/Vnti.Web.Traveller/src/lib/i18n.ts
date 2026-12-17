import { countryName, direction, formatters, translator, type Locale } from '@vnti/ui/i18n';
import { ar } from './messages/ar.js';
import { en } from './messages/en.js';
import { uiAr, uiEn } from '@vnti/ui/messages';
import { ar as pcAr, en as pcEn } from '@vnti/ui/potential-countries/messages';

/** Text and formatting for one request's locale. Use t('key') for text and f.date(...) for values. */
export function i18n(locale: Locale) {
	const t = translator({ en: { ...uiEn, ...en, ...pcEn }, ar: { ...uiAr, ...ar, ...pcAr } }, locale);
	return {
		locale,
		dir: direction(locale),
		t,
		f: formatters(locale),
		/** A counted noun: the form of the key (one, two, few, other) that the language's plural rules ask for. */
		n: (key: string, count: number) => {
			const rule = new Intl.PluralRules(locale).select(count);
			return t(`${key}.${['one', 'two', 'few'].includes(rule) ? rule : 'other'}`, { count });
		},
		country: countryName(locale),
		/** A status or enum value: its translation when there is one, else the value split into words. */
		status: (value: string | null | undefined) => {
			const key = `status.${value ?? 'Unknown'}`;
			const text = t(key);
			return text === key ? (value ?? '').replace(/([a-z])([A-Z])/g, '$1 $2') : text;
		}
	};
}
