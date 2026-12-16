import { createApi } from '@vnti/bff';

/** One government portal deployment serves one destination and talks only to that country's node. */
export const country = (process.env.COUNTRY ?? 'JM').toUpperCase();

export const api = createApi({
	baseUrl: process.env.NODE_API_URL ?? 'http://localhost:5201',
	refreshPath: '/auth/v1/refresh',
	secureCookies: process.env.SECURE_COOKIES === 'true'
});

/** Path under this destination's country-scoped API. */
export const countryPath = (path: string) => `/api/countries/${country}${path}`;
