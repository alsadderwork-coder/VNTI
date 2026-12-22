import type { Cookies } from '@sveltejs/kit';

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
