import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { addableServices } from '#lib/server/offer.js';
import type { CatalogueItem, CountryProfile, FirstApprovalPreview, SubmissionView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/** ADR-088: the applications, one line each; what the countries decide is on the application's own page. */
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	const [submissions, catalogue, countries, firstApproval] = await Promise.all([
		// ADR-049: submissions to several countries, with the status the traveller sees.
		api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(onSessionEnd),
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : [])),
		api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null)
	]);
	// Back from sending or paying: straight to that application. The payment provider knows only this page's address.
	const current = submissions.find((s) => s.open);
	if (current && (url.searchParams.has('submitted') || url.searchParams.has('paid'))) redirect(303, `/applications/${current.id}${url.search}`);
	// ADR-051: one application per traveller, shown with its countries; older closed ones stay listed.
	// An unpaid one is a draft and does not count yet (ADR-083).
	const open = !!current && current.subStatus !== 'Draft';
	const left = open ? addableServices(catalogue, countries, firstApproval, current).length : 0;
	// ADR-096: "Add a country" stands on the open application; without a list of countries nothing is claimed about them.
	const more = !open || catalogue.length === 0 ? null : left > 0 ? ('add' as const) : ('all' as const);
	return { submissions, openId: open ? current.id : null, more, discarded: url.searchParams.has('discarded') };
};

export const actions: Actions = {
	// ADR-028: lost or replaced phone; every destination cancels its wallet copies and sends a new offer.
	walletReset: async ({ cookies }) => {
		try {
			await api.call(cookies, '/api/traveller/wallet/reset', { method: 'POST', body: '{}' });
			return { walletReset: true };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
