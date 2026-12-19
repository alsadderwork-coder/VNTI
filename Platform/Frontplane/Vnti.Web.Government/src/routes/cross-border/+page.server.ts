import { error, fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { P, can } from '#lib/permissions.js';
import type { CountryRequestOptions, CrossBorderView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

const statuses = ['Pending', 'Released', 'Refused', 'NoRecord', 'Undeliverable', 'InvalidResponse'];

function allowed(locals: App.Locals) {
	const account = locals.account;
	if (!account) redirect(303, '/login');
	const incoming = can(account, P.crossBorderDecide);
	const outgoing = can(account, P.crossBorderRequest);
	if (!incoming && !outgoing) error(403, 'Not allowed');
	return { incoming, outgoing };
}

/**
 * OP items 13, 17-19: Country requests, with Incoming (other members ask this country; supervisors decide) and Outgoing
 * (this country's requests and their signed answers, and the New request form). Requests go directly between nodes.
 */
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	const tabs = allowed(locals);
	const wanted = url.searchParams.get('tab');
	const application = (url.searchParams.get('application') ?? '').trim();
	const tab = (wanted === 'outgoing' || application) && tabs.outgoing ? 'outgoing' : tabs.incoming ? 'incoming' : 'outgoing';
	const status = statuses.includes(url.searchParams.get('status') ?? '') ? url.searchParams.get('status')! : '';
	const pageNumber = Math.max(1, Number(url.searchParams.get('page')) || 1);
	const size = 25;
	const { range, valid, from, to } = await listRange(url);
	const options = tabs.outgoing ? await api.call<CountryRequestOptions>(cookies, countryPath('/cross-border-requests/options')).catch(onSessionEnd) : null;
	const base = { tab, tabs, status, application, range, options, requests: [] as CrossBorderView[], paging: { page: pageNumber, size, total: 0 } };
	if (!valid) return base;
	const query = new URLSearchParams({ page: String(pageNumber), size: String(size), from, to });
	if (status) query.set('status', status);
	if (tab === 'incoming' && !status) query.set('openOnly', 'false');
	if (tab === 'outgoing' && application) query.set('application', application);
	try {
		const { items, total } = await api.paged<CrossBorderView>(cookies, countryPath(`/cross-border-requests/${tab}?${query}`));
		return { ...base, requests: items, paging: { ...base.paging, total } };
	} catch (e) {
		const refused = rangeRefusal(e);
		if (refused) return { ...base, range: { ...range, errors: refused } };
		return onSessionEnd(e);
	}
};

export const actions: Actions = {
	decide: async ({ request, cookies, locals }) => {
		if (!allowed(locals).incoming) error(403, 'Not allowed');
		const form = await request.formData();
		const release = form.get('decision') === 'release';
		try {
			await api.call(cookies, countryPath(`/cross-border-requests/${form.get('id')}/decide`), {
				method: 'POST',
				body: JSON.stringify({
					release,
					scope: release ? form.getAll('scope').map(String) : [],
					note: String(form.get('note') ?? '').trim(),
					extraShared: String(form.get('extraShared') ?? '').trim() || null
				})
			});
			return { done: i18n(locals.locale).t(release ? 'xb.done.released' : 'xb.done.refused') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	/** O38: the provider asks to clarify; the requester answers or withdraws. */
	clarification: ({ request, cookies, locals }) => textAction(request, cookies, locals, 'clarification', allowed(locals).incoming, 'xb.done.clarificationAsked'),
	clarify: ({ request, cookies, locals }) => textAction(request, cookies, locals, 'clarify', allowed(locals).outgoing, 'xb.done.clarified'),
	withdraw: ({ request, cookies, locals }) => textAction(request, cookies, locals, 'withdraw', allowed(locals).outgoing, 'xb.done.withdrawn'),
	// OP item 13: the New request form (application by number, member, purpose, legal basis from the lookup, scope).
	request: async ({ request, cookies, locals }) => {
		if (!allowed(locals).outgoing) error(403, 'Not allowed');
		const form = await request.formData();
		const values = {
			applicationNumber: String(form.get('applicationNumber') ?? '').trim(),
			providerCountry: String(form.get('providerCountry') ?? ''),
			purpose: String(form.get('purpose') ?? '').trim(),
			legalBasisCode: String(form.get('legalBasisCode') ?? ''),
			scope: form.getAll('scope').map(String),
			extraRequested: String(form.get('extraRequested') ?? '').trim() || null
		};
		try {
			await api.call(cookies, countryPath('/cross-border-requests'), { method: 'POST', body: JSON.stringify(values) });
		} catch (e) {
			return fail(400, { error: message(e), values });
		}
		redirect(303, `/cross-border?tab=outgoing&application=${encodeURIComponent(values.applicationNumber)}`);
	}
};

async function textAction(request: Request, cookies: import('@sveltejs/kit').Cookies, locals: App.Locals, path: 'clarification' | 'clarify' | 'withdraw', permitted: boolean, done: string) {
	if (!permitted) error(403, 'Not allowed');
	const form = await request.formData();
	try {
		await api.call(cookies, countryPath(`/cross-border-requests/${form.get('id')}/${path}`), { method: 'POST', body: JSON.stringify({ text: String(form.get('text') ?? '').trim() }) });
		return { done: i18n(locals.locale).t(done) };
	} catch (e) {
		return fail(400, { error: message(e) });
	}
}
