import { api } from './api.js';
import type { CatalogueItem } from '#lib/types.js';

/** ADR-040: the published services of every member, readable before signing in. Empty when the service is down. */
export const catalogue = (): Promise<CatalogueItem[]> =>
	api.anonymous<CatalogueItem[]>('/catalogue').then(
		(r) => (r.ok ? r.body : []),
		() => []
	);
