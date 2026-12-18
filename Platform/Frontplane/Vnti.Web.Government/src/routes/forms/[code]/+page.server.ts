import { error, fail, redirect } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { ProductVersionView } from '#lib/types.js';
import type { CountryFormView } from '#lib/forms/types.js';
import { FORM_CODE } from '#lib/forms/types.js';
import type { LookupOptions } from '@vnti/ui/applicant-form.svelte';
import type { Actions, PageServerLoad } from './$types';

/** ADR-059: the form builder. "new" starts a form; any other code opens that form of the library. */
export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	requirePermission(locals, P.productsManage);
	const isNew = params.code === 'new';
	const [form, products] = await Promise.all([
		isNew
			? Promise.resolve(null)
			: api.call<CountryFormView>(cookies, countryPath(`/forms/${encodeURIComponent(params.code)}`)).catch((e) => {
					if (e instanceof ApiError && e.status === 404) error(404, 'Form not found.');
					return onSessionEnd(e);
				}),
		api.call<ProductVersionView[]>(cookies, countryPath('/products')).catch(() => [] as ProductVersionView[])
	]);
	// A list control takes its options from a lookup of the service that uses the form; the builder offers every
	// lookup the country's current services define (the newest version's options for the preview).
	const lookups: LookupOptions = {};
	for (const p of products.filter((p) => p.status !== 'Retired').sort((a, b) => b.versionNumber - a.versionNumber)) {
		try {
			const d = JSON.parse(p.designJson ?? p.definitionJson) as { lookups?: LookupOptions | null };
			for (const [name, options] of Object.entries(d.lookups ?? {})) lookups[name] ??= options;
		} catch {
			/* a definition that does not parse offers nothing */
		}
	}
	return { form, lookups };
};

export const actions: Actions = {
	save: async ({ request, cookies, locals, params }) => {
		const { t } = i18n(locals.locale);
		const f = await request.formData();
		const code = (params.code === 'new' ? String(f.get('code') ?? '') : params.code).trim().toUpperCase();
		if (!FORM_CODE.test(code)) return fail(400, { error: t('frm.codeRule') });
		let body: unknown;
		try {
			body = JSON.parse(String(f.get('form') ?? ''));
		} catch {
			return fail(400, { error: t('prod.done.invalidJson') });
		}
		try {
			if (params.code === 'new') {
				const exists = await api.call(cookies, countryPath(`/forms/${code}`)).then(() => true).catch(() => false);
				if (exists) return fail(400, { error: t('frm.exists', { code }) });
			}
			await api.call(cookies, countryPath(`/forms/${code}`), { method: 'PUT', body: JSON.stringify(body) });
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		// ADR-059: back to the table page once the change is saved.
		redirect(303, '/forms?done=frm.saved');
	}
};
