import { claimNext, loadQueue } from '#lib/server/case-queue.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = (event) => loadQueue('citizens', event);

export const actions: Actions = { claimNext: (event) => claimNext('citizens', event) };
