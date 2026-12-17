import { createApi } from '@vnti/bff';

/** One government portal deployment serves one destination and talks only to that country's node. */
export const country = (process.env.COUNTRY ?? 'JM').toUpperCase();

export const api = createApi({
	baseUrl: process.env.NODE_API_URL ?? 'http://localhost:5201',
	refreshPath: '/auth/v1/refresh',
	secureCookies: process.env.SECURE_COOKIES === 'true'
});

/**
 * ADR-052: the same portal also serves this country's citizen profile staff (duplicates, continuity, data subject
 * requests, trust store), who work against the country's home service with their own accounts and permissions.
 * The two sessions live side by side in separately named cookies; neither service ever sees the other's token.
 */
export const homeApi = createApi({
	baseUrl: process.env.HOME_API_URL ?? 'http://localhost:5101',
	refreshPath: '/auth/v1/platform/refresh',
	secureCookies: process.env.SECURE_COOKIES === 'true',
	cookiePrefix: 'vnti_home_'
});

/** Path under this destination's country-scoped API. */
export const countryPath = (path: string) => `/api/countries/${country}${path}`;
