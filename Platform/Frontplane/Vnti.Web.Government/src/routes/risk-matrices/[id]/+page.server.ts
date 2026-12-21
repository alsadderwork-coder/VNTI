import { error, fail, redirect } from '@sveltejs/kit';
import { ApiError, message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { Catalogue } from '#lib/designer/types.js';
import type { RiskMatrixVersion } from '#lib/risk-matrices.js';
import type { RiskMatrix } from '#lib/settings/RiskMatrixEditor.svelte';
import type { RiskTestResult } from '../../risk-matrix/+page.server.js';
import type { Actions, PageServerLoad } from './$types';

/**
 * ADR-069: one version of a library risk matrix. A draft is edited with the same builder as the country default;
 * a supervisor submits it with a change note and a second supervisor publishes it. "new" starts a new matrix.
 */
export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requirePermission(locals, P.productsManage);
	const [version, catalogue] = await Promise.all([
		params.id === 'new' ? Promise.resolve(null) : api.call<RiskMatrixVersion>(cookies, countryPath(`/workflow/risk-matrices/${encodeURIComponent(params.id)}`)).catch((e) => {
					if (e instanceof ApiError && e.status === 404) error(404, 'Risk matrix not found.');
					return onSessionEnd(e);
				}),
		api.call<Catalogue>(cookies, countryPath('/workflow/catalogue')).catch(() => null)
	]);
	return { version, catalogue, me: account.id };
};

const text = (form: FormData, key: string) => String(form.get(key) ?? '').trim();

function body(form: FormData) {
	let matrix: RiskMatrix | null = null;
	try {
		matrix = JSON.parse(text(form, 'riskJson')) as RiskMatrix;
	} catch {
		matrix = null;
	}
	const name: Record<string, string> = {};
	if (text(form, 'nameEn')) name.en = text(form, 'nameEn');
	if (text(form, 'nameAr')) name.ar = text(form, 'nameAr');
	return { name, description: text(form, 'description') || null, matrix };
}

const path = (id: string, action = '') => countryPath(`/workflow/risk-matrices/${encodeURIComponent(id)}${action}`);

export const actions: Actions = {
	save: async ({ request, cookies, locals, params }) => {
		const form = await request.formData();
		const t = i18n(locals.locale).t;
		const b = body(form);
		if (!b.matrix) return fail(400, { error: t('rm.invalid') });
		let created: RiskMatrixVersion | null = null;
		try {
			if (params.id === 'new') created = await api.call<RiskMatrixVersion>(cookies, countryPath('/workflow/risk-matrices'), { method: 'POST', body: JSON.stringify({ code: text(form, 'code').toUpperCase(), body: b }) });
			else await api.call(cookies, path(params.id), { method: 'PUT', body: JSON.stringify(b) });
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		if (created) redirect(303, `/risk-matrices/${created.id}`);
		return { done: t('rml.done.saved') };
	},
	newVersion: async ({ cookies, params }) => {
		let created: RiskMatrixVersion;
		try {
			const source = await api.call<RiskMatrixVersion>(cookies, path(params.id));
			created = await api.call<RiskMatrixVersion>(cookies, countryPath('/workflow/risk-matrices'), { method: 'POST', body: JSON.stringify({ code: source.code, body: source.body }) });
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		redirect(303, `/risk-matrices/${created.id}`);
	},
	submit: async ({ request, cookies, locals, params }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, path(params.id, '/submit'), { method: 'POST', body: JSON.stringify({ note: text(form, 'note') }) });
			return { done: i18n(locals.locale).t('rml.done.submitted') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	approve: async ({ cookies, locals, params }) => {
		try {
			await api.call(cookies, path(params.id, '/approve'), { method: 'POST' });
			return { done: i18n(locals.locale).t('rml.done.published') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	return: async ({ request, cookies, locals, params }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, path(params.id, '/return'), { method: 'POST', body: JSON.stringify({ note: text(form, 'note') }) });
			return { done: i18n(locals.locale).t('rml.done.returned') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	remove: async ({ cookies, params }) => {
		try {
			await api.call(cookies, path(params.id), { method: 'DELETE' });
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		redirect(303, '/risk-matrices');
	},
	test: async ({ request, cookies }) => {
		const form = await request.formData();
		let facts: Record<string, string> = {};
		try {
			facts = JSON.parse(text(form, 'factsJson') || '{}');
		} catch {
			/* empty facts */
		}
		try {
			const result = await api.call<RiskTestResult>(cookies, countryPath('/workflow/risk-matrices/test'), { method: 'POST', body: JSON.stringify({ matrix: body(form).matrix, facts }) });
			return { tested: result };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
