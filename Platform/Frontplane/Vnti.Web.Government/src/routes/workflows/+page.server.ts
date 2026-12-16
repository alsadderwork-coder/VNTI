import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { ProductVersionView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requirePermission(locals, P.productsManage);
	const products = await api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(onSessionEnd);
	return { products, me: account.id };
};

export const actions: Actions = {
	/** A new draft from any version: the designer opens on it. */
	newVersion: async ({ request, cookies }) => {
		const form = await request.formData();
		const products = await api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(onSessionEnd);
		const source = products.find((p) => p.id === form.get('id'));
		if (!source) return fail(404, { error: 'Version not found.' });
		let id: string;
		try {
			const created = await api.call<ProductVersionView>(cookies, countryPath('/products'), {
				method: 'POST',
				body: JSON.stringify({ productCode: source.productCode, name: source.name, definition: JSON.parse(source.designJson ?? source.definitionJson) })
			});
			id = created.id;
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, `/workflows/${id}`);
	}
};
