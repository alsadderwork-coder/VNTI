import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { ActivityBody, ActivityCatalogue, Catalogue, Connection } from '#lib/designer/types.js';
import type { CountryFormSummary } from '#lib/forms/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

// OP item 28: the activity catalogue (after AMAN's Activities page). Built-in operational activities are listed;
// the country adds HTTP, Notification and Additional information activities (ADR-071: no Document), published by a second supervisor.
export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requirePermission(locals, P.productsManage);
	const [catalogue, connections, forms, facts] = await Promise.all([
		api.call<ActivityCatalogue>(cookies, countryPath('/workflow/activities')),
		api.call<Connection[]>(cookies, countryPath('/workflow/connections')),
		api.call<CountryFormSummary[]>(cookies, countryPath('/forms')),
		// The facts an HTTP activity may send (Send) come from the workflow catalogue; without a workflow it holds no step facts.
		api.call<Catalogue>(cookies, countryPath('/workflow/catalogue'))
	]).catch(onSessionEnd);
	return { catalogue, connections, forms, facts, me: account.id };
};

const text = (form: FormData, key: string) => String(form.get(key) ?? '').trim();
const list = (form: FormData, key: string) => form.getAll(key).map((v) => String(v).trim());

/** Rows posted as parallel lists (name + fact, name + JSON pointer); a row with no name is dropped. The node validates the rest. */
function pairs<K extends string>(form: FormData, nameKey: string, valueKey: string, as: K): ({ name: string } & Record<K, string>)[] {
	const names = list(form, nameKey);
	const values = list(form, valueKey);
	return names.flatMap((name, i) => (name ? [{ name, [as]: values[i] ?? '' } as { name: string } & Record<K, string>] : []));
}

function body(form: FormData): ActivityBody {
	const category = text(form, 'category') as ActivityBody['category'];
	const days = Number(form.get('respondWithinDays') ?? 14);
	const documents = text(form, 'documents')
		.split('\n')
		.map((line) => line.trim())
		.filter(Boolean)
		.map((line) => (line.endsWith('?') ? { name: line.slice(0, -1).trim(), required: false } : { name: line, required: true }));
	return {
		category,
		name: { en: text(form, 'nameEn'), ar: text(form, 'nameAr') },
		description: text(form, 'descriptionEn') || text(form, 'descriptionAr') ? { en: text(form, 'descriptionEn'), ar: text(form, 'descriptionAr') } : null,
		appliesTo: form.getAll('appliesTo').map(String),
		autoProcess: false,
		http:
			category === 'http'
				? {
						connection: text(form, 'connection'),
						method: (text(form, 'method') || 'POST') as 'GET' | 'POST' | 'PUT',
						path: text(form, 'path') || '/',
						// A GET sends no body, so its fields are not kept.
						body: text(form, 'method') === 'GET' ? [] : pairs(form, 'sendName', 'sendFact', 'fact'),
						outputs: pairs(form, 'readName', 'readPath', 'path'),
						successCodes: text(form, 'successCodes')
							.split(',')
							.map((v) => Number(v.trim()))
							.filter((n) => Number.isInteger(n) && n > 0)
					}
				: null,
		notification:
			category === 'notification'
				? { message: text(form, 'message'), recipients: text(form, 'recipients') || 'traveller', officerRole: text(form, 'officerRole') || null }
				: null,
		request:
			category === 'document' || category === 'additionalInformation'
				? { question: text(form, 'question'), respondWithinDays: days, documents: category === 'document' ? documents : null, formCode: category === 'additionalInformation' ? text(form, 'formCode') || null : null }
				: null
	};
}

export const actions: Actions = {
	save: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const id = text(form, 'id');
		try {
			if (id) await api.call(cookies, countryPath(`/workflow/activities/${encodeURIComponent(id)}`), { method: 'PUT', body: JSON.stringify(body(form)) });
			else await api.call(cookies, countryPath('/workflow/activities'), { method: 'POST', body: JSON.stringify({ code: text(form, 'code').toUpperCase(), body: body(form) }) });
			return { done: i18n(locals.locale).t('act.done.saved') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	newVersion: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			const source = await api.call<{ code: string; body: ActivityBody }>(cookies, countryPath(`/workflow/activities/${encodeURIComponent(text(form, 'from'))}`));
			await api.call(cookies, countryPath('/workflow/activities'), { method: 'POST', body: JSON.stringify({ code: source.code, body: source.body }) });
			return { done: i18n(locals.locale).t('act.done.saved') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	submit: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/workflow/activities/${encodeURIComponent(text(form, 'id'))}/submit`), { method: 'POST', body: JSON.stringify({ note: text(form, 'note') }) });
			return { done: i18n(locals.locale).t('act.done.submitted') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	approve: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/workflow/activities/${encodeURIComponent(text(form, 'id'))}/approve`), { method: 'POST' });
			return { done: i18n(locals.locale).t('act.done.published') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	remove: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/workflow/activities/${encodeURIComponent(text(form, 'id'))}`), { method: 'DELETE' });
			return { done: i18n(locals.locale).t('wfl.done.deleted') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	return: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/workflow/activities/${encodeURIComponent(text(form, 'id'))}/return`), { method: 'POST', body: JSON.stringify({ note: text(form, 'note') }) });
			return { done: i18n(locals.locale).t('act.done.returned') };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
