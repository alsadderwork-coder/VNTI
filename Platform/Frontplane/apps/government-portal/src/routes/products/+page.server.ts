import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { PolicySimulation, ProductVersionView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requireConfiguration(locals);
	return { products: await api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(onSessionEnd), me: account.id };
};

function parse(text: string): unknown {
	try {
		return JSON.parse(text);
	} catch {
		return undefined;
	}
}

export const actions: Actions = {
	save: async ({ request, cookies }) => {
		const form = await request.formData();
		const id = String(form.get('id') ?? '');
		const productCode = String(form.get('productCode') ?? '').trim();
		const name = String(form.get('name') ?? '').trim();
		const text = String(form.get('definition') ?? '');
		const definition = parse(text);
		if (definition === undefined) return fail(400, { error: 'The definition is not valid JSON.', productCode, name, definition: text });
		try {
			if (id) await api.call(cookies, countryPath(`/products/${id}`), { method: 'PUT', body: JSON.stringify({ name, definition }) });
			else await api.call(cookies, countryPath('/products'), { method: 'POST', body: JSON.stringify({ productCode, name, definition }) });
			return { done: 'Draft saved. Publish it to make it available to travellers.' };
		} catch (error) {
			return fail(400, { error: message(error), productCode, name, definition: text });
		}
	},
	publish: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/products/${form.get('id')}/publish`), { method: 'POST' });
			return { done: 'Submitted. A second supervisor must approve it before it is published.' };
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
	approve: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/products/${form.get('id')}/approve`), { method: 'POST' });
			return { done: 'Approved and published. The hub catalogue updates shortly.' };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	return: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/products/${form.get('id')}/return`), {
				method: 'POST',
				body: JSON.stringify({ reason: String(form.get('reason') ?? '').trim() })
			});
			return { done: 'Returned to draft.' };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
