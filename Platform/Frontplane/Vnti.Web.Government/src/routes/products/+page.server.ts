import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { LegalBasisView, PolicySimulation, ProductVersionView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requireConfiguration(locals);
	const [products, legalBasis] = await Promise.all([
		api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(onSessionEnd),
		// ADR-033 R3: the node's legal-basis register; publication is blocked while it has problems.
		api.call<LegalBasisView>(cookies, countryPath('/legal-basis')).catch(() => null)
	]);
	return { products, legalBasis, me: account.id };
};

function parse(text: string): unknown {
	try {
		return JSON.parse(text);
	} catch {
		return undefined;
	}
}

export const actions: Actions = {
	save: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const id = String(form.get('id') ?? '');
		const productCode = String(form.get('productCode') ?? '').trim();
		const name = String(form.get('name') ?? '').trim();
		const text = String(form.get('definition') ?? '');
		const definition = parse(text);
		if (definition === undefined) return fail(400, { error: i18n(locals.locale).t('prod.done.invalidJson'), productCode, name, definition: text });
		try {
			if (id) await api.call(cookies, countryPath(`/products/${id}`), { method: 'PUT', body: JSON.stringify({ name, definition }) });
			else await api.call(cookies, countryPath('/products'), { method: 'POST', body: JSON.stringify({ productCode, name, definition }) });
			return { done: i18n(locals.locale).t('prod.done.saved') };
		} catch (error) {
			return fail(400, { error: message(error), productCode, name, definition: text });
		}
	},
	publish: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			const changeNote = String(form.get('changeNote') ?? '').trim();
			await api.call(cookies, countryPath(`/products/${form.get('id')}/publish`), { method: 'POST', body: JSON.stringify({ changeNote }) });
			return { done: i18n(locals.locale).t('prod.done.submitted') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	simulate: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			const simulation = await api.call<PolicySimulation>(cookies, countryPath(`/products/${form.get('id')}/simulate`), { method: 'POST' });
			return { simulation };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	approve: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/products/${form.get('id')}/approve`), { method: 'POST' });
			return { done: i18n(locals.locale).t('prod.done.published') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	return: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/products/${form.get('id')}/return`), {
				method: 'POST',
				body: JSON.stringify({ reason: String(form.get('reason') ?? '').trim() })
			});
			return { done: i18n(locals.locale).t('prod.done.returned') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
