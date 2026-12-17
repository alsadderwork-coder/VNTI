import { redirect } from '@sveltejs/kit';
import { HP, can } from '#lib/permissions.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = ({ locals }) => {
	if (locals.account) redirect(303, locals.account.role === 'country-admin' ? '/users' : '/applications');
	// ADR-052: citizen profile staff only.
	const profile = locals.profileAccount;
	if (profile) redirect(303, can(profile, HP.trustStoreManage) && !can(profile, HP.duplicateReview) ? '/profiles/trust-store' : can(profile, HP.duplicateReview) ? '/profiles/duplicates' : '/profiles/audit');
	redirect(303, '/login');
};
