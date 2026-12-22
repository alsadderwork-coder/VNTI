import research from '@vnti/ui/potential-countries.json';
import type { PotentialCountries } from '@vnti/ui/potential-countries.svelte';
import { sharedContent } from '#lib/server/shared-content.js';
import type { PageServerLoad } from './$types';

// Public research page (no sign-in). ADR-073: the operator may publish a newer data set with the shared content; this
// country shows it unless it hides that section. Otherwise the data file bundled with the portal is used.
export const load: PageServerLoad = async () => {
	const shared = await sharedContent();
	const published = shared?.content.potentialCountries as PotentialCountries | undefined;
	const usable = published && typeof published === 'object' && Array.isArray((published as { countries?: unknown }).countries) && (published as { meta?: unknown }).meta;
	return { research: (usable ? published : research) as unknown as PotentialCountries };
};
