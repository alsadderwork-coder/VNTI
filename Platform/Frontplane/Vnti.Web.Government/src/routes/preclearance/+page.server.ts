import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import { createService } from '#lib/server/new-service.js';
import type { ProductVersionView } from '#lib/types.js';
import type { FeeBreakdown } from '#lib/services.js';
import type { Actions, PageServerLoad } from './$types';

/**
 * 22 Dec 2026 (Ahmad): each country offers one service, its pre-clearance (ADR-053), so this page shows that
 * service and its versions instead of a list of services. The data model still allows several (A366).
 */
export const load: PageServerLoad = async ({ locals, cookies }) => {
	requirePermission(locals, P.productsManage);
	const [products, fees] = await Promise.all([
		api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(onSessionEnd),
		api.call<FeeBreakdown[]>(cookies, countryPath('/products/fees')).catch(() => [] as FeeBreakdown[])
	]);
	return { products, fees };
};

export const actions: Actions = {
	/** The guided set-up form, offered while the country has no service yet. */
	create: async ({ request, cookies }) => createService(request, cookies),
	/** A new draft from a version, opened in the editor. */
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
		redirect(303, `/preclearance/${id}`);
	}
};
