import { redirect } from '@sveltejs/kit';
import type { PageServerLoad } from './$types';

// 21 Dec 2026 (Ahmad): the Products page was folded into Workflows (New service, Simulate) and Country settings
// (legal basis); old links land on Workflows.
export const load: PageServerLoad = () => redirect(308, '/workflows');
