import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, guard } from '#lib/server/api.js';
import { P } from '#lib/permissions.js';
import type { Statement } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = guard(locals.account, P.paymentsRead);
	return {
		statement: await api.call<Statement>(cookies, `/operator/v1/staff/settlement/statements/${encodeURIComponent(params.id)}`),
		canManage: account.permissions?.includes(P.settlementManage) ?? false
	};
};

export const actions: Actions = {
	transfer: async ({ request, cookies, locals, params }) => {
		guard(locals.account, P.settlementManage);
		const form = await request.formData();
		const values = { reference: String(form.get('reference') ?? ''), transferredOn: String(form.get('transferredOn') ?? ''), amount: Number(form.get('amount')) };
		try {
			await api.call(cookies, `/operator/v1/staff/settlement/statements/${encodeURIComponent(params.id)}/transfer`, { method: 'POST', body: JSON.stringify(values) });
		} catch (error) {
			return fail(400, { ...values, error: message(error) });
		}
		redirect(303, `/settlement/${params.id}?done=set.recorded`);
	}
};
