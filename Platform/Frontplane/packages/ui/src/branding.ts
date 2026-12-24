/**
 * Country branding (ADR-039, after AMAN's branding preferences): the active country settings carry title, slogan
 * and colours. Portals read it from the API's anonymous /settings/v1/branding and apply it as CSS variables, so
 * a change needs no release. Only public look and wording; nothing else is in it.
 */
import { flagOf } from './flag-colours.ts';

export type Branding = {
	title?: string | null;
	titleAr?: string | null;
	slogan?: string | null;
	sloganAr?: string | null;
	primary?: string | null;
	accent?: string | null;
	sidebar?: string | null;
	loginBackdrop?: string | null;
	logo?: string | null;
	/** OP item 1: the country's IANA time zone; list date ranges are its local days. */
	timeZone?: string | null;
};

const colour = /^#[0-9a-fA-F]{6}$/;
const valid = (value: string | null | undefined) => (value && colour.test(value) ? value.toLowerCase() : null);

/**
 * The colours Country settings wrote by themselves before ADR-077, whenever anything was saved there. All three together
 * mean that nobody chose a colour, so the flag's apply.
 */
const formerDefaults = { primary: '#2563eb', accent: '#0ea5e9', sidebar: '#0f172a' };

export type CountryColours = { primary: string; accent: string; sidebar: string; stripes: string[] };

/** The colours in force: the ones the country chose, else those of its flag. */
export function coloursOf(branding: Pick<Branding, 'primary' | 'accent' | 'sidebar'> | null | undefined, country: string | null | undefined): CountryColours {
	const flag = flagOf(country);
	const chosen = { primary: valid(branding?.primary), accent: valid(branding?.accent), sidebar: valid(branding?.sidebar) };
	const former = chosen.primary === formerDefaults.primary && chosen.accent === formerDefaults.accent && chosen.sidebar === formerDefaults.sidebar;
	if (former || (!chosen.primary && !chosen.accent && !chosen.sidebar)) return { ...flag };
	const own = { primary: chosen.primary ?? flag.primary, accent: chosen.accent ?? flag.accent, sidebar: chosen.sidebar ?? chosen.primary ?? flag.sidebar };
	const same = own.primary === flag.primary && own.accent === flag.accent && own.sidebar === flag.sidebar;
	return { ...own, stripes: same ? flag.stripes : [...new Set([own.primary, own.accent, own.sidebar])] };
}

type Rgb = [number, number, number];
const rgb = (hex: string): Rgb => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)) as Rgb;
const hexOf = (c: Rgb) => `#${c.map((v) => Math.round(v).toString(16).padStart(2, '0')).join('')}`;
const mix = (a: string, b: string, share: number) => hexOf(rgb(a).map((v, i) => v * share + rgb(b)[i] * (1 - share)) as Rgb);

/** WCAG 2.2 relative luminance and contrast ratio. */
function luminance(hex: string) {
	const [r, g, b] = rgb(hex).map((v) => {
		const c = v / 255;
		return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
	});
	return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}
export function contrast(a: string, b: string) {
	const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
	return (light + 0.05) / (dark + 0.05);
}

/** The colour itself when it reads on `ground`, else the nearest shade of it (darker or lighter) that does. */
export function readable(hex: string, ground: string, ratio: number): string {
	const towards = luminance(ground) > 0.18 ? '#000000' : '#ffffff';
	for (let share = 1; share > 0; share -= 0.04) {
		const shade = mix(hex, towards, share);
		if (contrast(shade, ground) >= ratio) return shade;
	}
	return towards;
}

const INK = '#0b1020';

/** Black, grey or white: a flag colour without a hue. */
function neutral(hex: string): boolean {
	const channels = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
	return Math.max(...channels) - Math.min(...channels) < 16;
}

/**
 * CSS variables for a country's colours, adjusted to the light or dark theme so that text stays readable (WCAG AA: 4.5
 * to 1 for text, 3 to 1 for graphics). They colour buttons, links, the active menu item and the flag ribbon; the VNTI
 * mark, the layout and the meaning of red, amber and green stay the same in every country.
 */
export function brandingStyle(branding: Branding | null | undefined, country?: string | null, theme: 'light' | 'dark' = 'light'): string {
	const c = coloursOf(branding, country);
	const dark = theme === 'dark';
	// The least favourable grounds of the theme: the page canvas in light, a raised card in dark.
	const ground = dark ? '#141d33' : '#f0f0f2';
	const menu = dark ? '#0e152a' : '#ffffff';
	// Links also stand on a light tint of themselves (primary/10), so a little more than 4.5.
	// A black flag colour lightened until it just reads is grey, and a grey button looks switched off: near white instead.
	const shade = (hex: string, on: string) => (dark && neutral(hex) ? '#eceef4' : readable(hex, on, 5.2));
	const primary = shade(c.primary, ground);
	const on = contrast('#ffffff', primary) >= 4.5 ? '#ffffff' : INK;
	const sidebar = shade(c.sidebar, menu);
	const activeGround = mix(sidebar, menu, dark ? 0.2 : 0.1);
	// Behind white text on the navy panels: the light of the panel keeps the hue but not the brightness of a yellow.
	const glow = (hex: string) => (contrast('#ffffff', hex) >= 4.5 ? hex : readable(hex, '#ffffff', 4.5));
	return [
		`--primary:${primary}`,
		`--primary-foreground:${on}`,
		`--ring:${primary}`,
		`--brand-accent:${readable(c.accent, ground, 3)}`,
		`--sidebar-primary:${sidebar}`,
		`--sidebar-primary-foreground:${contrast('#ffffff', sidebar) >= 4.5 ? '#ffffff' : INK}`,
		`--sidebar-accent:${activeGround}`,
		`--sidebar-accent-foreground:${readable(sidebar, activeGround, 4.5)}`,
		`--aurora-a:${glow(c.primary)}`,
		`--aurora-b:${glow(c.accent)}`,
		`--flag-ribbon:${ribbon(c.stripes)}`
	].join(';');
}

/** The flag's stripes side by side, as a background. */
export function ribbon(stripes: string[]): string {
	const width = 100 / stripes.length;
	return `linear-gradient(90deg,${stripes.map((s, i) => `${s} ${+(i * width).toFixed(2)}% ${+((i + 1) * width).toFixed(2)}%`).join(',')})`;
}

let cached: { at: number; value: Branding | null } | null = null;

/** Reads the active branding, kept for a minute per portal process; null when the API has none or is down. */
export async function loadBranding(baseUrl: string): Promise<Branding | null> {
	if (cached && Date.now() - cached.at < 60_000) return cached.value;
	let value: Branding | null = null;
	try {
		const response = await fetch(new URL('/settings/v1/branding', baseUrl), { signal: AbortSignal.timeout(2000) });
		if (response.ok) value = ((await response.json()) as { branding?: Branding | null }).branding ?? null;
	} catch {
		value = cached?.value ?? null;
	}
	cached = { at: Date.now(), value };
	return value;
}
