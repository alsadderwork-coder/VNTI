import { fail, redirect } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import { members as loadMembers } from '#lib/server/members.js';
import type { Actions, PageServerLoad } from './$types';

/**
 * ADR-063 (walkthrough item 2): the nationality is chosen before the account exists. A citizen of this country comes
 * from the start page with it set; a citizen of a country that is not a member picks it here from the non-member list.
 * ADR-096: from the sign-in page the citizen of this country is assumed, with "Change" beside it, and the typed e-mail comes along.
 */
export const load: PageServerLoad = async ({ url }) => {
	const { members, home } = await loadMembers();
	const homeNationality = members.find((m) => m.country === home)?.nationality ?? '';
	const asked = url.searchParams.get('nationality')?.toUpperCase() ?? homeNationality;
	if (!asked || (asked !== 'OTHER' && asked !== homeNationality)) redirect(303, '/start');
	return {
		email: url.searchParams.get('email') ?? '',
		homeCountry: home,
		nationality: asked === 'OTHER' ? null : asked,
		memberNationalities: members.map((m) => m.nationality)
	};
};

export const actions: Actions = {
	default: async ({ request, locals, getClientAddress }) => {
		const { t } = i18n(locals.locale);
		const form = await request.formData();
		const email = String(form.get('email') ?? '');
		const nationality = String(form.get('nationality') ?? '').trim().toUpperCase();
		const displayName = String(form.get('displayName') ?? '');
		if (String(form.get('password') ?? '') !== String(form.get('passwordConfirm') ?? '')) return fail(400, { email, nationality, displayName, error: t('reset.mismatch') });
		const result = await api.anonymous<{ detail?: string }>('/auth/v1/register', {
			method: 'POST',
			body: JSON.stringify({ email, password: form.get('password'), displayName, language: locals.locale, nationality })
		}, getClientAddress());
		if (!result.ok) return fail(result.status, { email, nationality, displayName, error: result.body?.detail ?? t('register.failed') });
		redirect(303, `/verify-email?email=${encodeURIComponent(email)}`);
	}
};
