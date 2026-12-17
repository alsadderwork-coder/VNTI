import { redirect } from '@sveltejs/kit';
import { catalogue } from '#lib/server/catalogue.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals }) => {
	if (locals.account) redirect(303, '/applications');
	return { catalogue: await catalogue() };
};
