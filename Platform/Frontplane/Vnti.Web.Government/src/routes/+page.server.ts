import { redirect } from '@sveltejs/kit';
import { HP, P, can, permissionsOf } from '#lib/permissions.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = ({ locals }) => {
	const account = locals.account;
	if (!account) redirect(303, '/login');
	// OP item 10: by permission, never by role name: an administrator without case access lands on Staff.
	if (can(account, P.usersManage) && !can(account, P.applicationsRead)) redirect(303, '/users');
	if (permissionsOf(account).has(P.applicationsRead)) redirect(303, '/applications');
	if (can(account, P.citizensRead)) redirect(303, '/citizens');
	// ADR-052: citizen profile staff land on their own work.
	if (can(account, HP.duplicates)) redirect(303, '/profiles/duplicates');
	if (can(account, HP.trustStore)) redirect(303, '/profiles/trust-store');
	if (can(account, HP.pkdSync)) redirect(303, '/profiles/pkd');
	if (can(account, HP.audit)) redirect(303, '/profiles/audit');
	redirect(303, '/applications');
};
