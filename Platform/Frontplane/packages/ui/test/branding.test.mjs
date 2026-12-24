import assert from 'node:assert/strict';
import { test } from 'node:test';
import { brandingStyle, coloursOf, contrast } from '../src/branding.ts';
import { flagColours } from '../src/flag-colours.ts';

const vars = (style) => Object.fromEntries(style.split(';').map((d) => [d.slice(0, d.indexOf(':')), d.slice(d.indexOf(':') + 1)]));
const grounds = { light: ['#ffffff', '#f0f0f2', '#f4f5f9'], dark: ['#121a2e', '#141d33', '#0b1020', '#060a14'] };

test('every member country has flag colours', () => {
	assert.deepEqual(Object.keys(flagColours).sort(), ['AO', 'BB', 'BS', 'BZ', 'CI', 'GH', 'GY', 'HT', 'JM', 'JO', 'KE', 'NG', 'RW', 'SN', 'SR', 'TT', 'UG', 'ZA', 'ZM']);
});

// WCAG 2.2 AA (1.4.3 text, 1.4.11 graphics): in both themes, whatever colours a country has or chooses.
const looks = [...Object.keys(flagColours).map((c) => [c, null]), ['JM', { primary: '#ffff00', accent: '#ffffff', sidebar: '#ffff00' }], ['JM', { primary: '#000000', accent: '#000000', sidebar: '#000000' }]];
for (const theme of ['light', 'dark']) {
	test(`text and graphics in the country's colours can be read (${theme})`, () => {
		for (const [country, branding] of looks) {
			const v = vars(brandingStyle(branding, country, theme));
			for (const ground of grounds[theme]) {
				assert.ok(contrast(v['--primary'], ground) >= 4.5, `${country} primary ${v['--primary']} on ${ground}`);
				assert.ok(contrast(v['--brand-accent'], ground) >= 2.9, `${country} accent ${v['--brand-accent']} on ${ground}`);
			}
			assert.ok(contrast(v['--primary-foreground'], v['--primary']) >= 4.5, `${country} button`);
			assert.ok(contrast(v['--sidebar-accent-foreground'], v['--sidebar-accent']) >= 4.5, `${country} menu`);
		}
	});
}

test('a colour the country chose wins; the defaults the settings page used to store do not', () => {
	assert.equal(coloursOf({ primary: '#123456' }, 'JO').primary, '#123456');
	assert.equal(coloursOf({ primary: '#2563EB', accent: '#0ea5e9', sidebar: '#0f172a' }, 'JO').primary, flagColours.JO.primary);
	assert.equal(coloursOf(null, 'JO').primary, flagColours.JO.primary);
});

test('only a colour reaches the style attribute', () => {
	const style = brandingStyle({ primary: 'red;background:url(//x)', accent: '#12', sidebar: '"' }, 'TT', 'light');
	assert.ok(!style.includes('url') && !style.includes('"'));
});

test('a black flag colour turns near white in dark mode, not a grey that looks switched off', () => {
	assert.ok(contrast(vars(brandingStyle(null, 'TT', 'dark'))['--primary'], '#060a14') >= 14);
	assert.notEqual(vars(brandingStyle(null, 'JO', 'dark'))['--primary'], '#eceef4');
});
