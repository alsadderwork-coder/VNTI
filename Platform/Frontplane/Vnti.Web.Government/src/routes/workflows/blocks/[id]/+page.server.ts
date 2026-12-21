import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { BlockView, Catalogue, Connection } from '#lib/designer/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requirePermission(locals, P.productsManage);
	const [block, catalogue, connections] = await Promise.all([
		api.call<BlockView>(cookies, countryPath(`/workflow/blocks/${params.id}`)).catch(onSessionEnd),
		api.call<Catalogue>(cookies, countryPath('/workflow/catalogue')),
		api.call<Connection[]>(cookies, countryPath('/workflow/connections'))
	]);
	return { block, catalogue, connections, me: account.id };
};

async function post(cookies: Parameters<typeof api.call>[0], path: string, body?: unknown) {
	try {
		await api.call(cookies, countryPath(path), { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });
	} catch (e) {
		return fail(400, { error: message(e) });
	}
	// ADR-059: back to the table page once the change is saved.
	redirect(303, '/workflows/blocks?done=des.done');
}

export const actions: Actions = {
	submit: async ({ request, cookies, params }) => post(cookies, `/workflow/blocks/${params.id}/submit`, { changeNote: String((await request.formData()).get('changeNote') ?? '').trim() }),
	remove: async ({ cookies, params }) => {
		try {
			await api.call(cookies, countryPath(`/workflow/blocks/${params.id}`), { method: 'DELETE' });
		} catch (e) {
			return fail(400, { error: message(e) });
		}
		redirect(303, '/workflows/blocks?done=wfl.done.deleted');
	},
	approve: async ({ cookies, params }) => post(cookies, `/workflow/blocks/${params.id}/approve`),
	return: async ({ request, cookies, params }) => post(cookies, `/workflow/blocks/${params.id}/return`, { reason: String((await request.formData()).get('reason') ?? '').trim() })
};
