import { error } from '@sveltejs/kit';
import { ApiError, documentResponse } from '@vnti/bff';
import { homeApi } from '#lib/server/api.js';
import { requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/** ADR-076: the selfie of a trip of this country's own traveller. The home service audits each opening. */
export const GET: RequestHandler = async ({ locals, cookies, params }) => {
	requireProfiles(locals, HP.trips);
	try {
		return documentResponse(await homeApi.file(cookies, `/api/platform/trips/${encodeURIComponent(params.id)}/photo`));
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
