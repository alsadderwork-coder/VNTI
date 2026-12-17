import { fail } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { homeApi } from '#lib/server/api.js';
import { homePost, onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP, can } from '#lib/permissions.js';
import { i18n } from '#lib/i18n.js';
import type { PkdOverview, PkdRun } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

/** ADR-057: largest PKD file the portal passes on (the home service has its own limit). */
const maxBytes = 64 * 1024 * 1024;

const countries = (value: FormDataEntryValue | null) =>
	String(value ?? '').split(/[\s,;]+/).map((c) => c.trim().toUpperCase()).filter((c) => c.length > 0);

const source = (f: FormData) => ({
	name: String(f.get('name') ?? '').trim(),
	url: String(f.get('url') ?? '').trim(),
	countries: countries(f.get('countries')),
	enabled: f.get('enabled') === 'on',
	pullEveryHours: Number(f.get('pullEveryHours') ?? 0) || 0
});

/** What one run did, as a sentence the page shows after a pull or an upload. */
function summary(run: PkdRun, t: (k: string, v?: Record<string, string | number>) => string) {
	if (!run.succeeded && run.certificates === 0 && run.crlsApplied === 0) return { error: t('pkd.failed', { problem: run.problem ?? '' }) };
	return { done: t('pkd.result', { staged: run.staged, duplicates: run.duplicates, skipped: run.skipped, crls: run.crlsApplied }) };
}

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requireProfiles(locals, HP.pkdSync);
	const overview = await homeApi.call<PkdOverview>(cookies, '/api/platform/pkd').catch(onProfileSessionEnd);
	return { overview, canApprove: can(account, HP.trustStore) };
};

export const actions: Actions = {
	add: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.pkdSync);
		return homePost(cookies, '/api/platform/pkd/sources', source(await request.formData()), i18n(locals.locale).t('pkd.done.added'));
	},
	change: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.pkdSync);
		const f = await request.formData();
		try {
			await homeApi.call(cookies, `/api/platform/pkd/sources/${f.get('id')}`, { method: 'PUT', body: JSON.stringify(source(f)) });
			return { done: i18n(locals.locale).t('pkd.done.changed') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	remove: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.pkdSync);
		const f = await request.formData();
		return homePost(cookies, `/api/platform/pkd/sources/${f.get('id')}/delete`, {}, i18n(locals.locale).t('pkd.done.removed'));
	},
	pull: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.pkdSync);
		const f = await request.formData();
		try {
			const run = await homeApi.call<PkdRun>(cookies, `/api/platform/pkd/sources/${f.get('id')}/pull`, { method: 'POST', body: '{}' });
			const result = summary(run, i18n(locals.locale).t);
			return result.error ? fail(400, result) : result;
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	upload: async ({ request, cookies, locals }) => {
		requireProfiles(locals, HP.pkdSync);
		const { t } = i18n(locals.locale);
		const f = await request.formData();
		const file = f.get('file');
		if (!(file instanceof File) || file.size === 0) return fail(400, { error: t('pkd.upload.none') });
		if (file.size > maxBytes) return fail(400, { error: t('pkd.upload.tooLarge') });
		const content = Buffer.from(await file.arrayBuffer()).toString('base64');
		try {
			const run = await homeApi.call<PkdRun>(cookies, '/api/platform/pkd/uploads', {
				method: 'POST',
				body: JSON.stringify({ fileName: file.name, content, countries: countries(f.get('countries')) })
			});
			const result = summary(run, t);
			return result.error ? fail(400, result) : result;
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
