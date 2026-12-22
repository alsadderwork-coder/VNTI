import { operatorCollects } from '#lib/server/collection.js';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = ({ locals }) => ({
	account: locals.account,
	locale: locals.locale,
	theme: locals.theme,
	rail: locals.rail,
	operatorCollects: operatorCollects()
});
