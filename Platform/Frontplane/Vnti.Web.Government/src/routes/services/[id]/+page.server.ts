import { redirect } from '@sveltejs/kit';
import type { PageServerLoad } from './$types';

// 22 Dec 2026: the service editor moved under /preclearance; old links keep working.
export const load: PageServerLoad = ({ params }) => redirect(308, `/preclearance/${params.id}`);
