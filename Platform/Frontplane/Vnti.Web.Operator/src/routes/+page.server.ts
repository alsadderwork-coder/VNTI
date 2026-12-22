import { redirect } from '@sveltejs/kit';
import { can, P } from '#lib/permissions.js';
import { operatorCollects } from '#lib/server/collection.js';
import type { PageServerLoad } from './$types';

/** The first page the account may open. */
export const load: PageServerLoad = ({ locals }) => {
	const account = locals.account;
	if (!account) redirect(303, '/login');
	// With the collection key off the money pages are hidden; the portal still manages the shared website content.
	if (operatorCollects() && can(account, P.paymentsRead)) redirect(303, '/overview');
	if (can(account, P.contentManage)) redirect(303, '/content');
	if (can(account, P.paymentsRead)) redirect(303, '/countries');
	redirect(303, '/login');
};
