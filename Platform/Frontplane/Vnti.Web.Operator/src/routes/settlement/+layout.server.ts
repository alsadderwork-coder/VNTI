import { error } from '@sveltejs/kit';
import { operatorCollects } from '#lib/server/collection.js';
import type { LayoutServerLoad } from './$types';

// Ahmad 22 Dec 2026: hidden while the demo key leaves collection to each country.
export const load: LayoutServerLoad = () => {
	if (!operatorCollects()) error(404, 'Settlement is used only when the operator collects fees (VNTI_PAYMENT_COLLECTION=operator).');
};
