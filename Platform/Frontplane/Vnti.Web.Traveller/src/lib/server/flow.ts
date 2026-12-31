import type { Cookies } from '@sveltejs/kit';
import type { ContactDetails, Employer, SubmissionView } from '#lib/types.js';

/**
 * ADR-063 (walkthrough item 18): what the guided application keeps between steps until it is submitted: the countries
 * chosen, the answers to their questions, and an employer or an address not complete enough for the profile yet. Kept in a cookie of this portal (httpOnly, 30 days) so the traveller can
 * stop and come back; everything else is saved in the profile at each step.
 */
export type FlowState = { countries: string[]; answers: Record<string, Record<string, string>>; employer?: Employer | null; contact?: Partial<ContactDetails> | null };

/** The key of the home country's own questions among the answers. */
export const HOME = 'home';

const NAME = 'vnti_flow';
const MAX_BYTES = 3800;

export function readFlow(cookies: Cookies): FlowState {
	try {
		const parsed = JSON.parse(cookies.get(NAME) ?? '{}');
		return { countries: Array.isArray(parsed.countries) ? parsed.countries.map(String) : [], answers: typeof parsed.answers === 'object' && parsed.answers ? parsed.answers : {}, employer: parsed.employer ?? null, contact: parsed.contact ?? null };
	} catch {
		return { countries: [], answers: {} };
	}
}

/** False when the state does not fit in the cookie (very long answers). */
export function writeFlow(cookies: Cookies, state: FlowState, secure: boolean): boolean {
	const value = JSON.stringify(state);
	if (encodeURIComponent(value).length > MAX_BYTES) return false;
	cookies.set(NAME, value, { path: '/', httpOnly: true, sameSite: 'lax', secure, maxAge: 60 * 60 * 24 * 30 });
	return true;
}

/** ADR-083: the countries and answers of an application that was not paid yet, to change them. */
export const flowOf = (draft: SubmissionView): FlowState => ({
	countries: [...new Set(draft.applications.filter((a) => a.role !== 'HomeApproval').map((a) => a.destination))],
	answers: Object.fromEntries(draft.applications.filter((a) => a.answers && Object.keys(a.answers).length).map((a) => [a.role === 'HomeApproval' ? HOME : `${a.destination}:${a.productCode}`, a.answers!]))
});

export function clearFlow(cookies: Cookies) {
	cookies.delete(NAME, { path: '/' });
}

/** The steps, in order. */
export const steps = ['details', 'countries', 'requirements', 'identity', 'review'] as const;
export type Step = (typeof steps)[number];
