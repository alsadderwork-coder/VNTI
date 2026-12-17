import { api } from '#lib/server/api.js';
import type { CountryProfile } from '#lib/types.js';

/** A member country a traveller can hold their profile with (ADR-051 decision 1). */
export type Member = { country: string; nationality: string; portal: string | null; hostsOthers: boolean };

/**
 * Full members that issue a nationality, with where their citizens sign up. `portal` is '' for this portal's own
 * country and null when that country has not published its traveller portal. Lanes-only members (ADR-028) take no
 * applications, so they hold no profiles either.
 */
export async function members(): Promise<{ members: Member[]; home: string }> {
	const home = (process.env.HOME_COUNTRY ?? '').toUpperCase();
	const profiles = await api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : ([] as CountryProfile[])));
	return {
		home,
		members: profiles
			.filter((p) => p.participation === 'full' && p.nationalityCode)
			.map((p) => ({ country: p.country, nationality: p.nationalityCode!, portal: p.country === home ? '' : (p.travellerPortalUrl ?? null), hostsOthers: p.acceptsNonMemberNationals !== false }))
	};
}
