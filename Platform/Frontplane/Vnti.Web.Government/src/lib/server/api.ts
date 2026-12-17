import { createApi } from '@vnti/bff';

/** One government portal deployment serves one destination and talks only to that country's node. */
export const country = (process.env.COUNTRY ?? 'JM').toUpperCase();

export const api = createApi({
	baseUrl: process.env.NODE_API_URL ?? 'http://localhost:5201',
	refreshPath: '/auth/v1/refresh',
	secureCookies: process.env.SECURE_COOKIES === 'true'
});

/**
 * ADR-052: the same portal serves this country's citizen profile work, against the country's home service. Staff have
 * one account (at the node); the home service accepts the node's access token for this country's staff and grants
 * only what their profile permissions map to. Same session cookies; a refresh always goes to the node.
 */
const nodeUrl = process.env.NODE_API_URL ?? 'http://localhost:5201';
export const homeApi = createApi({
	baseUrl: process.env.HOME_API_URL ?? 'http://localhost:5101',
	refreshPath: new URL('/auth/v1/refresh', nodeUrl).toString(),
	secureCookies: process.env.SECURE_COOKIES === 'true'
});

/** Path under this destination's country-scoped API. */
export const countryPath = (path: string) => `/api/countries/${country}${path}`;
