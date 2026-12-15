import { loadBranding } from '@vnti/ui/branding';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = async ({ locals }) => ({
	account: locals.account,
	locale: locals.locale,
	theme: locals.theme,
	rail: locals.rail,
	// Home country's active branding (ADR-039), cached for a minute; null keeps the VNTI look.
	branding: await loadBranding(process.env.HOME_API_URL ?? 'http://localhost:5101')
});
