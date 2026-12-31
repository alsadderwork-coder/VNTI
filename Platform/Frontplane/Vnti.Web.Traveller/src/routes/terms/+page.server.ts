import { sharedContent } from '#lib/server/shared-content.js';
import type { PageServerLoad } from './$types';

/** ADR-098: the terms the operator published; without them the built-in demo text shows. Open to everyone. */
export const load: PageServerLoad = async () => ({ terms: (await sharedContent())?.content.terms ?? null });
