import { redirect } from '@sveltejs/kit';
import { requireAccount } from '#lib/server/guard.js';
import { safeNext, setIdentityResult } from '#lib/server/capture.js';
import { checkIdentity } from '#lib/server/profile-actions.js';
import type { RequestHandler } from './$types';

/**
 * Where the provider's hosted capture page sends the traveller back (Ahmad 22 December 2026): the capture reference
 * goes to the home service's identity check, and the traveller returns to the page they came from with its outcome.
 */
export const GET: RequestHandler = async ({ url, cookies, locals }) => {
	requireAccount(locals, url);
	const next = safeNext(url.searchParams.get('next'));
	const capture = (url.searchParams.get('capture') ?? '').trim();
	if (!capture) redirect(303, next);
	const error = await checkIdentity(cookies, locals.locale, capture);
	setIdentityResult(cookies, error);
	redirect(303, next);
};
