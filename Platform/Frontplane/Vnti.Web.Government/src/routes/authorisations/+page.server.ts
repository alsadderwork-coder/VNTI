import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { listRange, rangeRefusal } from '#lib/server/range.js';
import { P } from '#lib/permissions.js';
import type { AuthorisationStatusReason, AuthorisationView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

const statuses = ['Active', 'Suspended', 'Revoked', 'Expired', 'RequiresRelink'];

/**
 * OP items 20 to 24: issued authorisations by issue day (local), exact search by number, passport or name (audited),
 * status filter, revocations waiting for a second supervisor.
 */
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	const account = requirePermission(locals, P.authorisationsManage);
	const q = (name: string, max = 60) => (url.searchParams.get(name) ?? '').trim().slice(0, max);
	const filters = {
		status: statuses.includes(q('status')) ? q('status') : '',
		number: q('number', 40),
		passport: q('passport', 30),
		name: q('name', 120),
		pending: url.searchParams.get('pending') === 'true'
	};
	const pageNumber = Math.max(1, Number(url.searchParams.get('page')) || 1);
	const size = 50;
	const { range, valid, from, to } = await listRange(url);
	const reasons = await api.call<AuthorisationStatusReason[]>(cookies, countryPath('/authorisations/reasons')).catch(onSessionEnd);
	const base = { me: account.id, filters, statuses, reasons, range, authorisations: [] as AuthorisationView[], paging: { page: pageNumber, size, total: 0 } };
	// A waiting revocation is shown whatever its issue day, so the second supervisor finds it.
	if (!valid && !filters.pending) return base;
	const query = new URLSearchParams({ page: String(pageNumber), size: String(size) });
	if (!filters.pending) {
		query.set('from', from);
		query.set('to', to);
	} else query.set('pendingRevocation', 'true');
	for (const key of ['status', 'number', 'passport', 'name'] as const) if (filters[key]) query.set(key, filters[key]);
	try {
		const { items, total } = await api.paged<AuthorisationView>(cookies, countryPath(`/authorisations?${query}`));
		return { ...base, authorisations: items, paging: { ...base.paging, total } };
	} catch (e) {
		const refused = rangeRefusal(e);
		if (refused) return { ...base, range: { ...range, errors: refused } };
		return onSessionEnd(e);
	}
};

const field = (form: FormData, name: string) => String(form.get(name) ?? '').trim();

export const actions: Actions = {
	status: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const status = field(form, 'status');
		const { t, status: label } = i18n(locals.locale);
		try {
			const outcome = await api.call<{ pendingApproval: boolean }>(cookies, countryPath(`/authorisations/${field(form, 'id')}/status`), {
				method: 'POST',
				body: JSON.stringify({
					status,
					reasonCode: field(form, 'reasonCode'),
					note: field(form, 'note') || null,
					suspendedUntil: status === 'Suspended' && field(form, 'suspendedUntil') ? field(form, 'suspendedUntil') : null
				})
			});
			const number = field(form, 'number');
			return { done: outcome?.pendingApproval ? t('auth.revokeRequested', { number }) : t('auth.done', { number, status: label(status) }) };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	approve: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/authorisations/${field(form, 'id')}/revocation/approve`), { method: 'POST' });
			return { done: i18n(locals.locale).t('auth.revokeApproved', { number: field(form, 'number') }) };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	cancel: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/authorisations/${field(form, 'id')}/revocation/cancel`), { method: 'POST', body: JSON.stringify({ note: field(form, 'note') || null }) });
			return { done: i18n(locals.locale).t('auth.revokeCancelled', { number: field(form, 'number') }) };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
