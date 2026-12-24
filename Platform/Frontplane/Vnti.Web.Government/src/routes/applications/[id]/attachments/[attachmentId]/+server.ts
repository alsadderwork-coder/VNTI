import { error } from '@sveltejs/kit';
import { ApiError, documentResponse } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/**
 * ADR-040: a traveller's document or (ADR-076) photo, fetched with the officer's session. The node audits each opening.
 * Pictures and PDF open in the document viewer; anything else is a download. Never cached.
 */
export const GET: RequestHandler = async ({ locals, cookies, params, url }) => {
	requirePermission(locals, P.applicationsRead);
	try {
		const file = await api.file(cookies, countryPath(`/applications/${params.id}/attachments/${params.attachmentId}`));
		return documentResponse(file, url.searchParams.has('download'));
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
