import { createApi } from '@vnti/bff';

/** The traveller portal talks to the Platform Hub only (ADR-002). */
export const api = createApi({
	baseUrl: process.env.HUB_API_URL ?? 'http://localhost:5100',
	refreshPath: '/auth/v1/refresh',
	secureCookies: process.env.SECURE_COOKIES === 'true'
});
