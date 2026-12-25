import { json } from '@sveltejs/kit';
import { ApiError } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { requireAccount } from '#lib/server/guard.js';
import type { TravellerAttachment } from '#lib/types.js';
import type { RequestHandler } from './$types';

const failure = (e: unknown) => json({ error: e instanceof Error ? e.message : 'failed' }, { status: e instanceof ApiError ? e.status : 500 });

/**
 * ADR-040: one document at a time, so a request stays well under the portal's body limit. The home service checks the
 * requirement, type and size, and keeps the file encrypted until the application is submitted.
 */
export const POST: RequestHandler = async ({ locals, cookies, request, url }) => {
	requireAccount(locals, new URL('/profile', url));
	const body = await request.json();
	try {
		return json(await api.call<TravellerAttachment>(cookies, '/api/traveller/attachments', { method: 'POST', body: JSON.stringify(body) }));
	} catch (e) {
		return failure(e);
	}
};

export const DELETE: RequestHandler = async ({ locals, cookies, url }) => {
	requireAccount(locals, new URL('/profile', url));
	const id = url.searchParams.get('id') ?? '';
	if (!/^[0-9a-f-]{36}$/i.test(id)) return json({ error: 'bad id' }, { status: 400 });
	try {
		await api.call(cookies, `/api/traveller/attachments/${id}`, { method: 'DELETE' });
		return new Response(null, { status: 204 });
	} catch (e) {
		return failure(e);
	}
};
