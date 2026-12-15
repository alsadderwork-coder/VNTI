import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireConfiguration(locals);
	const [head, verify] = await Promise.all([
		api.call<Record<string, unknown>>(cookies, countryPath('/audit/head')).catch(onSessionEnd),
		api.call<Record<string, unknown>>(cookies, countryPath('/audit/verify')).catch(onSessionEnd)
	]);
	return { head, verify };
};
