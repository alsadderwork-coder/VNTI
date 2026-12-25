import { error } from '@sveltejs/kit';
import { ApiError, documentResponse } from '@vnti/bff';
import { homeApi } from '#lib/server/api.js';
import { requireProfiles } from '#lib/server/profiles.js';
import { HP } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/** ADR-079: the picture of a passport page, for a reviewer of this country. The home service audits each opening. */
export const GET: RequestHandler = async ({ locals, cookies, params }) => {
	requireProfiles(locals, HP.duplicates);
	try {
		return documentResponse(await homeApi.file(cookies, `/api/platform/documents/${encodeURIComponent(params.documentId)}/page`));
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
