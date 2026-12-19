/**
 * Country branding (ADR-039, after AMAN's branding preferences): the active country settings carry title, slogan
 * and colours. Portals read it from the API's anonymous /settings/v1/branding and apply it as CSS variables, so
 * a change needs no release. Only public look and wording; nothing else is in it.
 */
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

/** CSS variable declarations for the colours that are set and well-formed. */
export function brandingStyle(branding: Branding | null | undefined): string {
	if (!branding) return '';
	const parts: string[] = [];
	const primary = branding.primary && colour.test(branding.primary) ? branding.primary : null;
	const accent = branding.accent && colour.test(branding.accent) ? branding.accent : null;
	if (primary) parts.push(`--primary:${primary}`, `--ring:${primary}`);
	// ADR-046, ADR-048: the second colour shows on the signed-out map only; buttons and icons use the primary colour.
	if (accent) parts.push(`--brand-accent:${accent}`);
	// The sidebar background stays the theme's (light and dark); the country colour marks the active item.
	if (branding.sidebar && colour.test(branding.sidebar)) parts.push(`--sidebar-primary:${branding.sidebar}`);
	return parts.join(';');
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
