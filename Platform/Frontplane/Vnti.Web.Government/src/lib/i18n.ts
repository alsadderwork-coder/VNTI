import { countryName, direction, formatters, translator, type Locale } from '@vnti/ui/i18n';
import { ar } from './messages/ar.js';
import { en } from './messages/en.js';
import { adminAr } from './messages/admin.ar.js';
import { adminEn } from './messages/admin.en.js';
import { uiAr, uiEn } from '@vnti/ui/messages';
import { opAr } from './messages/op.ar.js';
import { opEn } from './messages/op.en.js';
import { officerAr } from './messages/officer.ar.js';
import { officerEn } from './messages/officer.en.js';
import { ar as pcAr, en as pcEn } from '@vnti/ui/potential-countries/messages';

/** Text and formatting for one request's locale. Use t('key') for text and f.date(...) for values. */
export function i18n(locale: Locale) {
	const t = translator({ en: { ...uiEn, ...en, ...pcEn, ...adminEn, ...opEn, ...officerEn }, ar: { ...uiAr, ...ar, ...pcAr, ...adminAr, ...opAr, ...officerAr } }, locale);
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
		/** A country's name in this language, from its two-letter code. */
		country: countryName(locale),
		/** A cross-border data scope. */
		scope: (value: string) => t(`scope.${value}`)
	};
}
