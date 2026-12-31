import { createApi } from '@vnti/bff';

/** The traveller portal talks to the Platform Home only (ADR-002). */
export const api = createApi({
	baseUrl: process.env.HOME_API_URL ?? 'http://localhost:5101',
	refreshPath: '/auth/v1/refresh',
	remember: true,
	secureCookies: process.env.SECURE_COOKIES === 'true'
});
