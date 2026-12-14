import type { Handle } from '@sveltejs/kit/hooks';
import { api } from '#lib/server/api.js';

export const handle: Handle = async ({ event, resolve }) => {
	event.locals.account = api.account(event.cookies) ?? null;
	const response = await resolve(event);
	response.headers.set('x-frame-options', 'DENY');
	response.headers.set('referrer-policy', 'same-origin');
	return response;
};
