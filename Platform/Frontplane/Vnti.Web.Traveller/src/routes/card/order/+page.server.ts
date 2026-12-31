import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { cities } from '#lib/server/cities.js';
import { members as loadMembers } from '#lib/server/members.js';
import { contactFrom } from '#lib/server/profile-actions.js';
import type { CombinedCard, ProfileView } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

// ADR-082: the printed card, to the address given here. The profile's address is only the starting point: it stays as it is.
export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	const [card, profile, { members, home }, cityLists] = await Promise.all([
		api.call<CombinedCard>(cookies, '/api/traveller/card').catch(onSessionEnd),
		api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd),
		loadMembers(),
		cities()
	]);
	if (!card.card?.canOrder) redirect(303, '/card');
	return {
		contact: profile.contact ?? null,
		cities: cityLists,
		nationality: profile.registeredNationality ?? profile.personal?.nationality ?? '',
		homeNationality: members.find((m) => m.country === home)?.nationality ?? '',
		again: card.card.printOrders.length > 0
	};
};

export const actions: Actions = {
	default: async ({ request, locals, cookies, url }) => {
		requireAccount(locals, url);
		const parsed = contactFrom(await request.formData(), locals.locale);
		if ('error' in parsed) return fail(400, { error: parsed.error });
		try {
			await api.call(cookies, '/api/traveller/card/orders', { method: 'POST', body: JSON.stringify({ delivery: parsed.contact ?? null }) });
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, '/card?done=card.order.done');
	}
};
