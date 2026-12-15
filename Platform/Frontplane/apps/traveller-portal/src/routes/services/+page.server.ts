import { api } from '#lib/server/api.js';
import type { CatalogueItem } from '#lib/types.js';
import type { PageServerLoad } from './$types';

/** ADR-040: the published services of every member, readable before signing in. */
export const load: PageServerLoad = async () => {
	const catalogue = await api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : []));
	return { catalogue };
};
