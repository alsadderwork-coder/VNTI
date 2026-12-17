import { homeApi } from '#lib/server/api.js';
import { onProfileSessionEnd, requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import type { ChainVerification } from '#lib/types.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireProfiles(locals, HP.auditRead);
	const result = await homeApi.call<{ home: ChainVerification; vault: ChainVerification }>(cookies, '/api/platform/audit/verify').catch(onProfileSessionEnd);
	return { result };
};
