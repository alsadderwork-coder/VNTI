import { redirect } from '@sveltejs/kit';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = ({ locals }) => {
	if (!locals.account) redirect(303, '/login');
	redirect(303, locals.account.role === 'country-admin' ? '/users' : '/applications');
};
