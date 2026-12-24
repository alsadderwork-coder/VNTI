import { error } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import type { CatalogueItem, CountryProfile } from '#lib/types.js';
import type { PageServerLoad } from './$types';

/** ADR-040: one service as its destination published it: content, documents, fees and entries. */
export const load: PageServerLoad = async ({ params }) => {
	const [catalogue, countries] = await Promise.all([
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		api.anonymous<CountryProfile[]>('/country-profiles').then((r) => (r.ok ? r.body : []))
	]);
	const item = catalogue.find((c) => c.destination === params.destination.toUpperCase() && c.productCode === params.productCode);
	if (!item) error(404, 'Service not found.');
	// ADR-077: this page wears the colours of the country it is about.
	return { item, colours: countries.find((c) => c.country === item.destination)?.colours ?? null };
};
