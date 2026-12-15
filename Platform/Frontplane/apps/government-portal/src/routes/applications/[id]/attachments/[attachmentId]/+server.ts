import { error } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { RequestHandler } from './$types';

/**
 * ADR-040: a traveller's document, fetched with the officer's session. The node audits each opening.
 * Sent as a download, never inline, and never cached.
 */
export const GET: RequestHandler = async ({ locals, cookies, params }) => {
	requirePermission(locals, P.applicationsRead);
	try {
		const file = await api.file(cookies, countryPath(`/applications/${params.id}/attachments/${params.attachmentId}`));
		return new Response(file.bytes, {
			headers: {
				'content-type': file.contentType,
				'content-disposition': file.disposition ?? 'attachment',
				'cache-control': 'no-store',
				'x-content-type-options': 'nosniff'
			}
		});
	} catch (e) {
		error(e instanceof ApiError ? e.status : 500, e instanceof Error ? e.message : 'failed');
	}
};
