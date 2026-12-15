import { error, fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { ProductVersionView } from '#lib/types.js';
import type { BlockView, Catalogue, Connection } from '#lib/designer/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requirePermission(locals, P.productsManage);
	const products = await api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(onSessionEnd);
	const version = products.find((p) => p.id === params.id);
	if (!version) error(404, 'Version not found.');
	const [catalogue, connections, blocks, cases] = await Promise.all([
		api.call<Catalogue>(cookies, countryPath(`/workflow/catalogue?productId=${version.id}`)),
		api.call<Connection[]>(cookies, countryPath('/workflow/connections')),
		api.call<BlockView[]>(cookies, countryPath('/workflow/blocks')),
		api.call<{ id: string; description: string }[]>(cookies, countryPath(`/products/${version.id}/dry-run/cases`)).catch(() => [])
	]);
	const published = products.find((p) => p.productCode === version.productCode && p.status === 'Published');
	return { version, catalogue, connections, blocks, cases, me: account.id, published: published?.id ?? null };
};

export const actions: Actions = {
	submit: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/products/${params.id}/publish`), { method: 'POST', body: JSON.stringify({ changeNote: String(form.get('changeNote') ?? '').trim() }) });
			return { done: i18n(locals.locale).t('prod.done.submitted') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	approve: async ({ cookies, params, locals }) => {
		try {
			await api.call(cookies, countryPath(`/products/${params.id}/approve`), { method: 'POST' });
			return { done: i18n(locals.locale).t('prod.done.published') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	return: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/products/${params.id}/return`), { method: 'POST', body: JSON.stringify({ reason: String(form.get('reason') ?? '').trim() }) });
			return { done: i18n(locals.locale).t('prod.done.returned') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
