import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, guard } from '#lib/server/api.js';
import { P } from '#lib/permissions.js';
import type { ContentState, SharedContent } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	guard(locals.account, P.contentManage);
	return { state: await api.call<ContentState>(cookies, '/operator/v1/staff/content') };
};

export const actions: Actions = {
	save: async ({ request, cookies, locals }) => {
		guard(locals.account, P.contentManage);
		const form = await request.formData();
		let content: SharedContent;
		try {
			content = JSON.parse(String(form.get('content') ?? '{}')) as SharedContent;
		} catch {
			return fail(400, { error: 'content' });
		}
		try {
			await api.call(cookies, '/operator/v1/staff/content/draft', { method: 'PUT', body: JSON.stringify(content) });
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, '/content?done=cn.saved');
	},
	publish: async ({ request, cookies, locals }) => {
		guard(locals.account, P.contentManage);
		const form = await request.formData();
		try {
			await api.call(cookies, '/operator/v1/staff/content/publish', { method: 'POST', body: JSON.stringify({ changeNote: form.get('changeNote') || null }) });
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, '/content?done=cn.published.done');
	},
	discard: async ({ cookies, locals }) => {
		guard(locals.account, P.contentManage);
		try {
			await api.call(cookies, '/operator/v1/staff/content/draft', { method: 'DELETE' });
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, '/content?done=cn.discarded');
	}
};
