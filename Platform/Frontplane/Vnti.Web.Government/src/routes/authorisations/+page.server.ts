import { redirect } from '@sveltejs/kit';
import type { PageServerLoad } from './$types';

/** ADR-094: the page is gone; an approval is found in the lists of cases, by its number or status, and handled there or on a trip. */
export const load: PageServerLoad = ({ url }) => {
	const query = new URLSearchParams();
	const number = url.searchParams.get('number');
	if (number) query.set('number', number);
	if (url.searchParams.get('pending') === 'true') query.set('status', 'AwaitingSupervisor');
	redirect(303, query.size ? `/applications?${query}` : '/applications');
};
