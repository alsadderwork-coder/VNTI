import { api, guard } from '#lib/server/api.js';
import { P } from '#lib/permissions.js';
import type { OperatorCountry, OperatorPayment } from '#lib/types.js';
import type { PageServerLoad } from './$types';

const pageSize = 25;

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	guard(locals.account, P.paymentsRead);
	const country = url.searchParams.get('country') ?? '';
	const status = url.searchParams.get('status') ?? '';
	const page = Math.max(1, Number(url.searchParams.get('page') ?? 1) || 1);
	const query = new URLSearchParams({ skip: String((page - 1) * pageSize), take: String(pageSize) });
	if (country) query.set('country', country);
	if (status) query.set('status', status);
	const [result, countries] = await Promise.all([
		api.call<{ items: OperatorPayment[]; total: number }>(cookies, `/operator/v1/staff/payments?${query}`),
		api.call<OperatorCountry[]>(cookies, '/operator/v1/staff/countries')
	]);
	return { ...result, countries, filter: { country, status }, page, pages: Math.max(1, Math.ceil(result.total / pageSize)), pageSize };
};
