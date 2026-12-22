import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, guard } from '#lib/server/api.js';
import { P } from '#lib/permissions.js';
import type { OpenBalance, Statement } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = guard(locals.account, P.paymentsRead);
	const [open, statements] = await Promise.all([
		api.call<OpenBalance[]>(cookies, '/operator/v1/staff/settlement/open'),
		api.call<Statement[]>(cookies, '/operator/v1/staff/settlement/statements')
	]);
	return { open, statements, canManage: account.permissions?.includes(P.settlementManage) ?? false };
};

export const actions: Actions = {
	prepare: async ({ request, cookies, locals }) => {
		guard(locals.account, P.settlementManage);
		const form = await request.formData();
		let statement: Statement;
		try {
			statement = await api.call<Statement>(cookies, '/operator/v1/staff/settlement/statements', {
				method: 'POST',
				body: JSON.stringify({ country: form.get('country'), currency: form.get('currency') })
			});
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, `/settlement/${statement.id}?done=set.prepared`);
	}
};
