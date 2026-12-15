import { error, fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { ProductVersionView } from '#lib/types.js';
import type { FeeBreakdown } from '#lib/services.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

/** ADR-040: one service version's traveller content, documents, entries and fees. */
export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requirePermission(locals, P.productsManage);
	const products = await api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(onSessionEnd);
	const version = products.find((p) => p.id === params.id);
	if (!version) error(404, 'Version not found.');
	const fees = await api.call<FeeBreakdown>(cookies, countryPath(`/products/${version.id}/fees`)).catch(() => null);
	return { version, fees, me: account.id };
};

const act = async (locale: Parameters<typeof i18n>[0], key: string, call: () => Promise<unknown>) => {
	try {
		await call();
		return { done: i18n(locale).t(key) };
	} catch (e) {
		return fail(400, { error: message(e) });
	}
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
		return act(locals.locale, 'svc.saved', () =>
			api.call(cookies, countryPath(`/products/${params.id}`), { method: 'PUT', body: JSON.stringify({ name: String(form.get('name') ?? '').trim(), definition }) })
		);
	},
	submit: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		return act(locals.locale, 'prod.done.submitted', () =>
			api.call(cookies, countryPath(`/products/${params.id}/publish`), { method: 'POST', body: JSON.stringify({ changeNote: String(form.get('changeNote') ?? '').trim() }) })
		);
	},
	approve: async ({ cookies, params, locals }) =>
		act(locals.locale, 'prod.done.published', () => api.call(cookies, countryPath(`/products/${params.id}/approve`), { method: 'POST' })),
	return: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		return act(locals.locale, 'prod.done.returned', () =>
			api.call(cookies, countryPath(`/products/${params.id}/return`), { method: 'POST', body: JSON.stringify({ reason: String(form.get('reason') ?? '').trim() }) })
		);
	}
};
