import { error, fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { ProductVersionView } from '#lib/types.js';
import type { FeeBreakdown } from '#lib/services.js';
import type { LookupSummary } from '#lib/lookups.js';
import type { CountryFormSummary } from '#lib/forms/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

/** ADR-040: one service version's traveller content, documents, entries and fees. */
export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requirePermission(locals, P.productsManage);
	const products = await api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(onSessionEnd);
	const version = products.find((p) => p.id === params.id);
	if (!version) error(404, 'Version not found.');
	const [fees, forms, library] = await Promise.all([
		api.call<FeeBreakdown>(cookies, countryPath(`/products/${version.id}/fees`)).catch(() => null),
		// ADR-059: the forms library, to choose the form each nationality fills in.
		api.call<CountryFormSummary[]>(cookies, countryPath('/forms')).catch(() => [] as CountryFormSummary[]),
		// ADR-072: the lookup library a choice question names; submission copies its active items in.
		api.call<LookupSummary[]>(cookies, countryPath('/lookups')).catch(() => [] as LookupSummary[])
	]);
	return { version, fees, forms, library, me: account.id };
};

const act = async (key: string, call: () => Promise<unknown>) => {
	try {
		await call();
	} catch (e) {
		return fail(400, { error: message(e) });
	}
	// ADR-059: back to the table page once the change is saved.
	redirect(303, `/preclearance?done=${key}`);
};

export const actions: Actions = {
	save: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		let definition: unknown;
		try {
			definition = JSON.parse(String(form.get('definition') ?? ''));
		} catch {
			return fail(400, { error: i18n(locals.locale).t('prod.done.invalidJson') });
		}
		return act('svc.saved', () =>
			api.call(cookies, countryPath(`/products/${params.id}`), { method: 'PUT', body: JSON.stringify({ name: String(form.get('name') ?? '').trim(), definition }) })
		);
	},
	submit: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		return act('prod.done.submitted', () =>
			api.call(cookies, countryPath(`/products/${params.id}/publish`), { method: 'POST', body: JSON.stringify({ changeNote: String(form.get('changeNote') ?? '').trim() }) })
		);
	},
	approve: async ({ cookies, params, locals }) =>
		act('prod.done.published', () => api.call(cookies, countryPath(`/products/${params.id}/approve`), { method: 'POST' })),
	return: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		return act('prod.done.returned', () =>
			api.call(cookies, countryPath(`/products/${params.id}/return`), { method: 'POST', body: JSON.stringify({ reason: String(form.get('reason') ?? '').trim() }) })
		);
	}
};
