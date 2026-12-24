import type { Cookies } from '@sveltejs/kit';
import type { ProfileView } from '#lib/types.js';

/**
 * Ahmad 22 December 2026: a step that a real provider hosts looks like the real one. The identity check sends the
 * traveller to the provider's hosted capture page (SimID Verify on the simulator in development and demo) and the page
 * sends them back here with a capture reference. Without SIMULATOR_PUBLIC_URL the portal keeps the typed reference.
 */
const base = () => (process.env.SIMULATOR_PUBLIC_URL ?? '').replace(/\/+$/, '');

/** Only a path of this portal may follow the return; anything else goes to the profile. */
export const safeNext = (next: string | null) => (next && next.startsWith('/') && !next.startsWith('//') && !next.startsWith('/\\') ? next : '/profile');

/** The hosted capture page for an identity check that comes back to `/identity/return` and then to `next`. */
export function captureUrl(origin: string, next: string): string | null {
	if (!base()) return null;
	const back = `${origin}/identity/return?next=${encodeURIComponent(safeNext(next))}`;
	return `${base()}/capture?country=${encodeURIComponent(process.env.HOME_COUNTRY ?? '')}&return=${encodeURIComponent(back)}`;
}

/** A capture page that comes straight back to `back` (a trip form keeps the reference and sends it with the trip). */
export function captureUrlTo(back: string): string | null {
	return base() ? `${base()}/capture?country=${encodeURIComponent(process.env.HOME_COUNTRY ?? '')}&return=${encodeURIComponent(back)}` : null;
}

/**
 * ADR-077: on a test system the issuing country's records are the simulator's civil register, which shows exactly which
 * detail differed. The address of its list of checks when the last document check failed there, else null.
 */
export function registerUrl(profile: ProfileView): string | null {
	const last = profile.evidence.filter((e) => e.kind === 'DocumentAuthenticity').sort((a, b) => b.observedAt.localeCompare(a.observedAt))[0];
	const passport = profile.documents.find((d) => d.id === last?.documentId);
	return base() && last?.reasonCode && last.reasonCode !== 'document-rejected' && passport ? `${base()}/registry/${passport.issuingCountry.toLowerCase()}#checks` : null;
}

const flash = 'vnti_identity_result';

/** Keeps the outcome of the returned check for the page the traveller lands on. */
export function setIdentityResult(cookies: Cookies, error: string | null) {
	cookies.set(flash, error ? `error:${error}` : 'ok', { path: '/', httpOnly: true, sameSite: 'lax', secure: process.env.SECURE_COOKIES === 'true', maxAge: 120 });
}

/** Reads and clears that outcome: undefined when there is none, null when the check passed, else the message. */
export function takeIdentityResult(cookies: Cookies): string | null | undefined {
	const value = cookies.get(flash);
	if (value === undefined) return undefined;
	cookies.delete(flash, { path: '/' });
	return value.startsWith('error:') ? value.slice(6) : null;
}
