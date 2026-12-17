import { loadBranding } from '@vnti/ui/branding';
import { catalogue } from '#lib/server/catalogue.js';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = async ({ locals, url }) => ({
	account: locals.account,
	locale: locals.locale,
	theme: locals.theme,
	rail: locals.rail,
	// For the map beside the signed-out forms (ADR-048).
	destinations: !locals.account && /^\/(login|register|verify-email|start)\/?$/.test(url.pathname) ? [...new Set((await catalogue()).map((c) => c.destination))] : [],
	// Home country's active branding (ADR-039), cached for a minute; null keeps the VNTI look.
	branding: await loadBranding(process.env.HOME_API_URL ?? 'http://localhost:5101')
});
