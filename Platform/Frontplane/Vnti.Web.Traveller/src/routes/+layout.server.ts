import { loadBranding } from '@vnti/ui/branding';
import { redirect } from '@sveltejs/kit';

/**
 * ADR-063 (walkthrough item 18): until the first application is submitted the traveller sees only the guided flow,
 * plus language, sign out, help, member-country information and "Your data" (data-subject rights are never blocked).
 */
const OPEN_BEFORE_SUBMISSION = /^\/(application|logout|locale|data|potential-countries|services|terms|wallet|login|register|verify-email|start|forgot-password|reset-password)(\/|$)/;
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = async ({ locals, url }) => {
	if (locals.account && locals.applied === false && !OPEN_BEFORE_SUBMISSION.test(url.pathname)) redirect(303, '/application');
	return {
		account: locals.account,
		// Before the first application the menu has only what is open then (ADR-063).
		applied: locals.applied !== false,
		locale: locals.locale,
		theme: locals.theme,
		rail: locals.rail,
		homeCountry: (process.env.HOME_COUNTRY ?? '').toUpperCase(),
		// Home country's active branding (ADR-039), cached for a minute; without colours of its own the portal takes those of the flag (ADR-077).
		branding: await loadBranding(process.env.HOME_API_URL ?? 'http://localhost:5101')
	};
};
