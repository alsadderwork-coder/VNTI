import { api, guard } from '#lib/server/api.js';
import { P } from '#lib/permissions.js';
import type { OperatorCountry } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	guard(locals.account, P.paymentsRead);
	return { countries: await api.call<OperatorCountry[]>(cookies, '/operator/v1/staff/countries') };
};
