import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { LegalBasisView, PolicySimulation, ProductVersionView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import { copyServiceDefinition, newServiceDefinition, type NewServiceInput } from '#lib/service-template.js';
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

const int = (form: FormData, key: string, fallback: number) => {
	const value = Number(form.get(key));
	return Number.isFinite(value) ? Math.trunc(value) : fallback;
};

export const actions: Actions = {
	/** OP item 31: the guided "New service" form; the definition is built from the fields, never typed as JSON. */
	create: async ({ request, cookies }) => {
		const form = await request.formData();
		const productCode = String(form.get('productCode') ?? '').trim().toUpperCase();
		const name = String(form.get('name') ?? '').trim();
		const from = String(form.get('from') ?? '');
		const entries = String(form.get('entries') ?? 'multiple');
		const input: NewServiceInput = {
			description: String(form.get('description') ?? '').trim() || name,
			currency: String(form.get('currency') ?? '').trim(),
			feeAmount: Number(form.get('feeAmount') ?? 0) || 0,
			paymentRequired: form.get('paymentRequired') === 'on',
			validityDays: int(form, 'validityDays', 365),
			maxStayDays: int(form, 'maxStayDays', 90),
			maxEntries: entries === 'single' ? 1 : entries === 'limited' ? int(form, 'maxEntries', 2) : 0,
			firstApproval: (['none', 'accepted', 'required'].includes(String(form.get('firstApproval'))) ? String(form.get('firstApproval')) : 'none') as NewServiceInput['firstApproval']
		};
		let id: string;
		try {
			const source = from ? (await api.call<ProductVersionView[]>(cookies, countryPath('/products'))).find((p) => p.id === from) ?? null : null;
			const definition = source ? copyServiceDefinition(JSON.parse(source.definitionJson) as Record<string, unknown>, input) : newServiceDefinition(input);
			const created = await api.call<ProductVersionView>(cookies, countryPath('/products'), { method: 'POST', body: JSON.stringify({ productCode, name, definition }) });
			id = created.id;
		} catch (error) {
			return fail(400, { error: message(error), creating: true });
		}
		redirect(303, `/services/${id}`);
	},
	newVersion: async ({ request, cookies }) => {
		const form = await request.formData();
		let id: string;
		try {
			id = (await api.call<ProductVersionView>(cookies, countryPath(`/products/${form.get('id')}/new-version`), { method: 'POST' })).id;
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, `/services/${id}`);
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
