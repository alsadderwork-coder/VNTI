import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import { dayEnd, dayStart, type LocalText, type LookupImportResult, type LookupSummary, type LookupView } from '#lib/lookups.js';
import type { Actions, PageServerLoad } from './$types';

/** ADR-072: Workflow > Lookups (after AMAN's System > Lookups): the list on the left, the chosen lookup's items on the right. */
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requirePermission(locals, P.productsManage);
	const lookups = await api.call<LookupSummary[]>(cookies, countryPath('/lookups')).catch(onSessionEnd);
	const wanted = url.searchParams.get('code') ?? lookups[0]?.code ?? null;
	const selected = wanted && lookups.some((l) => l.code === wanted) ? await api.call<LookupView>(cookies, countryPath(`/lookups/${encodeURIComponent(wanted)}`)).catch(onSessionEnd) : null;
	return { lookups, selected };
};

const text = (form: FormData, key: string) => String(form.get(key) ?? '').trim();

/** English and Arabic from the dialog; other languages the record already had are kept. */
function localText(form: FormData, prefix: string): LocalText {
	let result: LocalText = {};
	try {
		result = JSON.parse(text(form, `${prefix}Other`) || '{}') as LocalText;
	} catch {
		result = {};
	}
	for (const language of ['en', 'ar']) {
		const value = text(form, `${prefix}${language === 'en' ? 'En' : 'Ar'}`);
		if (value) result[language] = value;
		else delete result[language];
	}
	return result;
}

function item(form: FormData) {
	const sort = text(form, 'sortIndex');
	return {
		code: text(form, 'itemCode'),
		label: localText(form, 'label'),
		sortIndex: sort === '' ? null : Number(sort),
		activeFrom: dayStart(text(form, 'activeFrom')),
		activeTo: dayEnd(text(form, 'activeTo'))
	};
}

const path = (code: string) => countryPath(`/lookups/${encodeURIComponent(code)}`);

export const actions: Actions = {
	create: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			const created = await api.call<LookupView>(cookies, countryPath('/lookups'), { method: 'POST', body: JSON.stringify({ code: text(form, 'code').toLowerCase(), name: localText(form, 'name') }) });
			return { done: i18n(locals.locale).t('lk.done.created'), code: created.code };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	rename: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, path(text(form, 'code')), { method: 'PUT', body: JSON.stringify({ name: localText(form, 'name') }) });
			return { done: i18n(locals.locale).t('lk.done.updated') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	saveItem: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const id = text(form, 'id');
		try {
			if (id) await api.call(cookies, `${path(text(form, 'code'))}/items/${encodeURIComponent(id)}`, { method: 'PUT', body: JSON.stringify(item(form)) });
			else await api.call(cookies, `${path(text(form, 'code'))}/items`, { method: 'POST', body: JSON.stringify(item(form)) });
			return { done: i18n(locals.locale).t(id ? 'lk.done.itemUpdated' : 'lk.done.itemAdded') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	retire: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, `${path(text(form, 'code'))}/items/${encodeURIComponent(text(form, 'id'))}/retire`, { method: 'POST' });
			return { done: i18n(locals.locale).t('lk.done.retired', { name: text(form, 'name') }) };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	import: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const file = form.get('file');
		if (!(file instanceof File) || file.size === 0) return fail(400, { error: i18n(locals.locale).t('lk.import.noFile') });
		if (file.size > 2_000_000) return fail(400, { error: i18n(locals.locale).t('lk.import.tooLarge') });
		let pkg: unknown;
		try {
			pkg = JSON.parse(await file.text());
		} catch {
			return fail(400, { error: i18n(locals.locale).t('lk.import.notJson') });
		}
		try {
			const result = await api.call<LookupImportResult>(cookies, countryPath('/lookups/import'), { method: 'POST', body: JSON.stringify({ package: pkg, overwrite: form.get('overwrite') === 'on' }) });
			return {
				done: i18n(locals.locale).t('lk.import.done', { created: result.created.length, merged: result.merged.length, skipped: result.skipped.length }),
				skipped: result.skipped
			};
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
