import { redirect } from '@sveltejs/kit';
import { can, P } from '#lib/permissions.js';
import type { PageServerLoad } from './$types';

/** The first page the account may open. */
export const load: PageServerLoad = ({ locals }) => {
	const account = locals.account;
	if (!account) redirect(303, '/login');
	if (can(account, P.paymentsRead)) redirect(303, '/overview');
	if (can(account, P.contentManage)) redirect(303, '/content');
	redirect(303, '/login');
};
