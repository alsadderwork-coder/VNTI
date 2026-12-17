import { redirect } from '@sveltejs/kit';
import { catalogue } from '#lib/server/catalogue.js';
import { members } from '#lib/server/members.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals }) => {
	if (locals.account) redirect(303, '/applications');
	const [items, start] = await Promise.all([catalogue(), members()]);
	return { catalogue: items, members: start.members };
};
