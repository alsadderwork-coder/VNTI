import { error } from '@sveltejs/kit';
import { ApiError, documentResponse } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/** ADR-098: the small picture of a document on the case page. Part of showing the case, so not recorded as opening the document. Never cached. */
export const GET: RequestHandler = async ({ locals, cookies, params }) => {
	requirePermission(locals, P.applicationsRead);
	try {
		return documentResponse(await api.file(cookies, countryPath(`/applications/${params.id}/attachments/${params.attachmentId}/picture`)));
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
