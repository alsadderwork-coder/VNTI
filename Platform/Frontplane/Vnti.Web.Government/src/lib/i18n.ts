import { direction, formatters, translator, type Locale } from '@vnti/ui/i18n';
import { ar } from './messages/ar.js';
import { en } from './messages/en.js';
import { adminAr } from './messages/admin.ar.js';
import { adminEn } from './messages/admin.en.js';
import { ar as pcAr, en as pcEn } from '@vnti/ui/potential-countries/messages';

/** Text and formatting for one request's locale. Use t('key') for text and f.date(...) for values. */
export function i18n(locale: Locale) {
	const t = translator({ en: { ...en, ...pcEn, ...adminEn }, ar: { ...ar, ...pcAr, ...adminAr } }, locale);
	return {
		locale,
		dir: direction(locale),
		t,
		f: formatters(locale),
		/** A status or enum value: its translation when there is one, else the value split into words. */
		status: (value: string | null | undefined) => {
			const key = `status.${value ?? 'Unknown'}`;
			const text = t(key);
			return text === key ? (value ?? '').replace(/([a-z])([A-Z])/g, '$1 $2') : text;
		},
		/** A cross-border data scope. */
		scope: (value: string) => t(`scope.${value}`)
	};
}
