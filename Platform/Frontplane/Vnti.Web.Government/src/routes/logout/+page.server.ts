import { redirect } from '@sveltejs/kit';
import { api, homeApi } from '#lib/server/api.js';
import type { Actions } from './$types';

export const actions: Actions = {
	default: async ({ cookies }) => {
		await api.signOut(cookies, '/auth/v1/logout');
		// The home service has no sign-out for staff tokens; the access token runs out on its own.
		homeApi.clear(cookies);
		redirect(303, '/login');
	}
};
