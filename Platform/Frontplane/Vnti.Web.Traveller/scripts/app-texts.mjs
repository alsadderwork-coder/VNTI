/**
 * ADR-079: the traveller app shows the portal's own texts. This writes them, with the country list and the calling codes,
 * to Platform/Mobile/Vnti.Wallet.Core/Texts, where the app embeds them. `npm run check` runs it with --check, so a text
 * changed here and not in the app fails the build. Write: npm run app-texts
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { getCountries, getCountryCallingCode } from 'libphonenumber-js/min';
import { uiAr, uiEn } from '../../packages/ui/src/messages.ts';
import { worldCountries } from '../../packages/ui/src/countries.ts';
import { ar } from '../src/lib/messages/ar.ts';
import { en } from '../src/lib/messages/en.ts';

const target = new URL('../../../Mobile/Vnti.Wallet.Core/Texts/', import.meta.url);
const calling = new Set(getCountries());
const files = {
	'web.en.json': { ...uiEn, ...en },
	'web.ar.json': { ...uiAr, ...ar },
	'web.countries.json': worldCountries.map(([alpha3, alpha2]) => [alpha3, alpha2, calling.has(alpha2) ? getCountryCallingCode(alpha2) : ''])
};

const lines = (value) => (Array.isArray(value) ? `[\n${value.map((v) => `  ${JSON.stringify(v)}`).join(',\n')}\n]\n` : `${JSON.stringify(value, null, 2)}\n`);
const check = process.argv.includes('--check');
let old = 0;
for (const [name, value] of Object.entries(files)) {
	const file = new URL(name, target);
	const text = lines(value);
	if (!check) {
		writeFileSync(file, text);
		continue;
	}
	let current = '';
	try {
		current = readFileSync(file, 'utf8').replaceAll('\r\n', '\n');
	} catch {
		// Reported below as different.
	}
	if (current !== text) {
		old++;
		console.error(`The app's copy of the texts is not up to date: Platform/Mobile/Vnti.Wallet.Core/Texts/${name}. Run "npm run app-texts" in Vnti.Web.Traveller.`);
	}
}
process.exit(old ? 1 : 0);
