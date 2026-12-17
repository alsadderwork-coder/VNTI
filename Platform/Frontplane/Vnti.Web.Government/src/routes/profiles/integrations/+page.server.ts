import { homeApi } from '#lib/server/api.js';
import { onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import type { HomeAdapter, HomeAdapterHealth } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireProfiles(locals, HP.integrations);
	const [adapters, health] = await Promise.all([
		homeApi.call<HomeAdapter[]>(cookies, '/api/platform/integrations').catch(onProfileSessionEnd),
		homeApi.call<HomeAdapterHealth[]>(cookies, '/api/platform/integrations/health').catch(onProfileSessionEnd)
	]);
	return { adapters: adapters.filter((a) => a.direction === 'outbound'), health };
};
