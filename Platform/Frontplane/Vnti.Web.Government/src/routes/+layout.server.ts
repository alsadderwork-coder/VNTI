import { loadBranding } from '@vnti/ui/branding';
import { country } from '#lib/server/api.js';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = async ({ locals }) => ({
	account: locals.account,
	profileAccount: locals.profileAccount,
	country,
	locale: locals.locale,
	theme: locals.theme,
	rail: locals.rail,
	branding: await loadBranding(process.env.NODE_API_URL ?? 'http://localhost:5201')
});
