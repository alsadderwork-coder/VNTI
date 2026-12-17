import { catalogue } from '#lib/server/catalogue.js';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async () => ({ catalogue: await catalogue() });
