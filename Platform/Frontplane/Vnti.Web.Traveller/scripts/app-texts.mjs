/**
 * ADR-079: the traveller app shows the portal's own texts. This writes them, with the country list, the calling codes, the
 * flag colours and the potential countries research, to Platform/Mobile/Vnti.Wallet.Core/Texts, where the app embeds them,
 * and the colours the portal works out for a few countries, which a unit test compares with the app's. `npm run check` runs it with --check, so a text
 * changed here and not in the app fails the build. Write: npm run app-texts
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { getCountries, getCountryCallingCode } from 'libphonenumber-js/min';
import { uiAr, uiEn } from '../../packages/ui/src/messages.ts';
import { worldCountries } from '../../packages/ui/src/countries.ts';
import { brandingStyle } from '../../packages/ui/src/branding.ts';
import { flagColours, vntiColours } from '../../packages/ui/src/flag-colours.ts';
import { ar as pcAr, en as pcEn } from '../../packages/ui/src/potential-countries/messages.ts';
import { ar } from '../src/lib/messages/ar.ts';
import { en } from '../src/lib/messages/en.ts';

const target = new URL('../../../Mobile/Vnti.Wallet.Core/Texts/', import.meta.url);
const calling = new Set(getCountries());
const research = JSON.parse(readFileSync(new URL('../../packages/ui/src/potential-countries/potential-countries.json', import.meta.url), 'utf8'));

// Every flag, and colours a country could choose: light, dark, grey, one alone, and the former defaults.
const chosen = [
	{ country: 'JM', primary: '#ffdd00', accent: '#00ffcc', sidebar: '#fff8dc' },
	{ country: 'TT', primary: '#808080', accent: '#111111', sidebar: '#000000' },
	{ country: 'JO', primary: '#5B2A86' },
	{ country: 'BB', primary: '#2563eb', accent: '#0ea5e9', sidebar: '#0f172a' },
	{ country: 'XX' }
];
const samples = [...Object.keys(flagColours).map((country) => ({ country })), ...chosen].flatMap(({ country, ...colours }) =>
	['light', 'dark'].map((theme) => ({ country, theme, ...colours, style: brandingStyle(colours, country, theme) }))
);

const files = {
	'web.en.json': { ...uiEn, ...en, ...pcEn },
	'web.ar.json': { ...uiAr, ...ar, ...pcAr },
	'web.colours.json': { ...flagColours, VNTI: vntiColours },
	'web.research.json': research,
	'../../../Backplane/Vnti.UnitTests/Wallet/portal-colours.json': samples,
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
		console.error(`The app's copy is not up to date: Platform/Mobile/Vnti.Wallet.Core/Texts/${name}. Run "npm run app-texts" in Vnti.Web.Traveller.`);
	}
}
process.exit(old ? 1 : 0);
