import { redirect } from '@sveltejs/kit';
import { members as loadMembers } from '#lib/server/members.js';
import type { PageServerLoad } from './$types';

/**
 * ADR-051 decision 1: every sign-up starts by choosing a nationality. A citizen of a member country signs up with
 * their own country; anyone else chooses a member that accepts citizens of non-members, which then holds the profile.
 */
export const load: PageServerLoad = async ({ url, locals }) => {
	if (locals.account) redirect(303, '/');
	const { members, home } = await loadMembers();
	const citizen = url.searchParams.get('citizen')?.toUpperCase() ?? null;
	const own = members.find((m) => m.country === citizen);
	// A member's citizen goes straight to their own country's sign-up page, nationality set (ADR-063, walkthrough item 2).
	const signIn = url.searchParams.get('for') === 'login';
	if (own && own.portal !== null) redirect(303, signIn ? `${own.portal}/login` : `${own.portal}/register?nationality=${own.nationality}`);
	return { members, citizen: citizen === 'OTHER' ? 'OTHER' : own ? citizen : null, home, signIn };
};
