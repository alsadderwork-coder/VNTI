import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { BlockView, Catalogue } from '#lib/designer/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requirePermission(locals, P.productsManage);
	const [blocks, catalogue] = await Promise.all([
		api.call<BlockView[]>(cookies, countryPath('/workflow/blocks')),
		api.call<Catalogue>(cookies, countryPath('/workflow/catalogue'))
	]).catch(onSessionEnd);
	return { blocks, catalogue };
};

export const actions: Actions = {
	create: async ({ request, cookies }) => {
		const form = await request.formData();
		const code = String(form.get('code') ?? '').trim();
		const name = String(form.get('name') ?? '').trim();
		const from = String(form.get('from') ?? '');
		let id: string;
		try {
			const source = from ? await api.call<BlockView>(cookies, countryPath(`/workflow/blocks/${from}`)) : null;
			const steps = source?.steps ?? [
				{ id: 'start', type: 'notification', next: 'done', notification: { message: '' } },
				{ id: 'done', type: 'end' }
			];
			const created = await api.call<BlockView>(cookies, countryPath('/workflow/blocks'), {
				method: 'POST',
				body: JSON.stringify({ code: source?.code ?? code, name: source?.name ?? name, description: source?.description ?? null, steps })
			});
			id = created.id;
		} catch (error) {
			return fail(400, { error: message(error), code, name });
		}
		redirect(303, `/workflows/blocks/${id}`);
	}
};
