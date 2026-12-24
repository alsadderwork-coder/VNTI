import { loadBranding } from '@vnti/ui/branding';
import { redirect } from '@sveltejs/kit';
import { catalogue } from '#lib/server/catalogue.js';
import { api } from '#lib/server/api.js';
import type { SubmissionView } from '#lib/types.js';

/**
 * ADR-063 (walkthrough item 18): until the first application is submitted the traveller sees only the guided flow,
 * plus language, sign out, help, member-country information and "Your data" (data-subject rights are never blocked).
 */
const OPEN_BEFORE_SUBMISSION = /^\/(application|logout|locale|data|potential-countries|services|wallet|login|register|verify-email|start|forgot-password|reset-password)(\/|$)/;
const APPLIED = 'vnti_applied';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = async ({ locals, url, cookies }) => {
	if (locals.account && !cookies.get(APPLIED) && !OPEN_BEFORE_SUBMISSION.test(url.pathname)) {
		const submissions = await api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(() => null);
		if (submissions && submissions.length === 0) redirect(303, '/application');
		if (submissions) cookies.set(APPLIED, '1', { path: '/', httpOnly: true, sameSite: 'lax', secure: url.protocol === 'https:', maxAge: 60 * 60 * 24 * 365 });
	}
	return {
		account: locals.account,
		locale: locals.locale,
		theme: locals.theme,
		rail: locals.rail,
		// For the map beside the signed-out forms (ADR-048).
		destinations: !locals.account && /^\/(login|register|verify-email|start|forgot-password|reset-password)\/?$/.test(url.pathname) ? [...new Set((await catalogue()).map((c) => c.destination))] : [],
		homeCountry: (process.env.HOME_COUNTRY ?? '').toUpperCase(),
		// Home country's active branding (ADR-039), cached for a minute; without colours of its own the portal takes those of the flag (ADR-077).
		branding: await loadBranding(process.env.HOME_API_URL ?? 'http://localhost:5101')
	};
};
