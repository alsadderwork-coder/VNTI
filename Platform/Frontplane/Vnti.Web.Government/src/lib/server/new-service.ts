import { fail, redirect, type Cookies } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import type { ProductVersionView } from '#lib/types.js';
import { copyServiceDefinition, newServiceDefinition, type NewServiceInput } from '#lib/service-template.js';

const int = (form: FormData, key: string, fallback: number) => {
	const value = Number(form.get(key));
	return Number.isFinite(value) ? Math.trunc(value) : fallback;
};

/** OP item 31: the guided set-up form (Pre-clearance page since 22 Dec 2026, while the country has no service); the definition is built from the fields, never typed as JSON. */
export async function createService(request: Request, cookies: Cookies) {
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
	redirect(303, `/preclearance/${id}`);
}
