import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { FeeBreakdown } from '#lib/services.js';
import type { PageServerLoad } from './$types';

/** ADR-040: every service's fee lines, tax, exemptions, expedite and the platform fee, per version. */
export const load: PageServerLoad = async ({ locals, cookies }) => {
	requirePermission(locals, P.productsManage);
	const fees = await api.call<FeeBreakdown[]>(cookies, countryPath('/products/fees')).catch(onSessionEnd);
	return { fees };
};
