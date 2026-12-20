import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P, can } from '#lib/permissions.js';
import type { RiskMatrixLibrary } from '#lib/risk-matrices.js';
import type { PageServerLoad } from './$types';

// ADR-069: the country's library of named risk matrices; the country default stays on the Default risk matrix page.
export const load: PageServerLoad = async ({ locals, cookies }) => {
	const account = requirePermission(locals, P.productsManage);
	const library = await api.call<RiskMatrixLibrary>(cookies, countryPath('/workflow/risk-matrices')).catch(onSessionEnd);
	return { library, canDefault: can(account, P.settingsManage) };
};
