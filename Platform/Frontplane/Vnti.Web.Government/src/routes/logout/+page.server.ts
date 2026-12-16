import { redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import type { Actions } from './$types';

export const actions: Actions = {
	default: async ({ cookies }) => {
		await api.signOut(cookies, '/auth/v1/logout');
		redirect(303, '/login');
	}
};
