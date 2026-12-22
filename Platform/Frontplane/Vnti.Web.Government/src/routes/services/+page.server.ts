import { redirect } from '@sveltejs/kit';
import type { PageServerLoad } from './$types';

// 22 Dec 2026 (Ahmad): each country has one service, so the Services list became the Pre-clearance page.
export const load: PageServerLoad = () => redirect(308, '/preclearance');
