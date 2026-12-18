import { redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import type { Actions } from './$types';

export const actions: Actions = {
	default: async ({ cookies }) => {
		await api.signOut(cookies, '/auth/v1/logout');
		// ADR-063: the next account on this browser is checked again for a first application.
		cookies.delete('vnti_applied', { path: '/' });
		cookies.delete('vnti_flow', { path: '/' });
		redirect(303, '/');
	}
};
