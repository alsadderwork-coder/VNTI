import { redirect } from '@sveltejs/kit';
import { createApi } from '@vnti/bff';
import { can } from '#lib/permissions.js';

/** ADR-073: the operator portal talks only to the operator service, never to a country deployment. */
export const api = createApi({
	baseUrl: process.env.OPERATOR_API_URL ?? 'http://localhost:5600',
	refreshPath: '/auth/v1/refresh',
	secureCookies: process.env.SECURE_COOKIES === 'true'
});

/** Signed in with the permission, or sent to sign in / the overview. */
export function guard(account: App.Locals['account'], permission: string) {
	if (!account) redirect(303, '/login');
	if (!can(account, permission)) redirect(303, '/');
	return account;
}
