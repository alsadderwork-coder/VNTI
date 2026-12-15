import research from '@vnti/ui/potential-countries.json';
import type { PotentialCountries } from '@vnti/ui/potential-countries.svelte';
import type { PageServerLoad } from './$types';

// Public research page (no sign-in): the data file is bundled with the portal; replacing the file
// in packages/ui/src/potential-countries is the only change a new research version needs.
export const load: PageServerLoad = () => ({ research: research as unknown as PotentialCountries });
