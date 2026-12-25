import { error } from '@sveltejs/kit';
import { ApiError, documentResponse } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { requireAccount } from '#lib/server/guard.js';
import type { RequestHandler } from './$types';

/** The traveller's own files, for the document viewer: uploads, financial documents and the two identity photos (ADR-076). */
const sources: Record<string, { id: RegExp; path: (id: string) => string }> = {
	attachments: { id: /^[0-9a-f-]{36}$/i, path: (id) => `/api/traveller/attachments/${id}/content` },
	financial: { id: /^[0-9a-f-]{36}$/i, path: (id) => `/api/traveller/financial/${id}/content` },
	photos: { id: /^(passport|live)$/, path: (id) => `/api/traveller/profile/photos/${id}` }
};

export const GET: RequestHandler = async ({ locals, cookies, params, url }) => {
	requireAccount(locals, url);
	const source = sources[params.kind];
	if (!source?.id.test(params.id)) error(404, 'Not found');
	try {
		return documentResponse(await api.file(cookies, source.path(params.id)), url.searchParams.has('download'));
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
