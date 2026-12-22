import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccountFor } from '#lib/server/guard.js';
import type { DraftView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/**
 * The home service sign-in step of OpenID4VCI authorisation code issuance (ADR-027). A destination node sends the
 * browser here with its request id and state; the signed-in traveller approves, the home service signs a statement
 * for that node, and the browser goes back to the node, which redirects to the wallet with a code.
 */
function params(url: URL) {
	const node = url.searchParams.get('node') ?? '';
	const request = url.searchParams.get('request') ?? '';
	const state = url.searchParams.get('state') ?? '';
	const valid = /^[A-Za-z]{2,3}$/.test(node) && /^[0-9a-f]{32}$/i.test(request) && state.length > 0 && state.length <= 128;
	return { node: node.toUpperCase(), request, state, valid };
}

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccountFor(locals, url);
	const p = params(url);
	if (!p.valid) return { ...p, granted: [] as DraftView[] };
	const drafts = await api.call<DraftView[]>(cookies, '/api/traveller/applications').catch(onSessionEnd);
	return { ...p, granted: drafts.filter((d) => d.destination === p.node && d.status === 'Granted') };
};

export const actions: Actions = {
	approve: async ({ request, cookies, url }) => {
		const p = params(url);
		if (!p.valid) return fail(400, { error: 'invalid' });
		const form = await request.formData();
		const draftId = String(form.get('draftId') ?? '') || null;
		let target: string;
		try {
			const result = await api.call<{ redirect: string }>(cookies, '/api/traveller/wallet/approve', {
				method: 'POST',
				body: JSON.stringify({ node: p.node, request: p.request, state: p.state, draftId })
			});
			target = result.redirect;
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		// Back to the wallet app, at the address the destination's service checked; it may be an app link, not a web page.
		redirect(303, target, { external: true });
	},
	cancel: async () => ({ cancelled: true })
};
