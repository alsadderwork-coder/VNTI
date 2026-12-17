import { redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import type { CountryProfile } from '#lib/types.js';
import type { PageServerLoad } from './$types';

/**
 * ADR-051 decision 1: every sign-up starts by choosing a country. A citizen of a member country signs up with their
 * own country; anyone else chooses a member that accepts citizens of non-members, which then holds the profile.
 */
export const load: PageServerLoad = async ({ url, locals }) => {
	if (locals.account) redirect(303, '/');
	const home = (process.env.HOME_COUNTRY ?? '').toUpperCase();
	const profiles = await api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : [] as CountryProfile[]));
	// Lanes-only members take no applications (ADR-028), so they hold no profiles either.
	const members = profiles
		.filter((p) => p.participation === 'full' && p.nationalityCode)
		.map((p) => ({ country: p.country, nationality: p.nationalityCode!, portal: p.country === home ? '' : (p.travellerPortalUrl ?? null), hostsOthers: p.acceptsNonMemberNationals !== false }));
	const citizen = url.searchParams.get('citizen')?.toUpperCase() ?? null;
	const own = members.find((m) => m.country === citizen);
	// A member's citizen goes straight to their own country's sign-up page.
	if (own && own.portal !== null) redirect(303, `${own.portal}/register`);
	return { members, citizen: citizen === 'OTHER' ? 'OTHER' : own ? citizen : null, home };
};
