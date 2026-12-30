import { fail, type RequestEvent } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import type { AuthorisationStatusReason } from '#lib/types.js';

const field = (form: FormData, name: string) => String(form.get(name) ?? '').trim();
const statusOf = { suspend: 'Suspended', reinstate: 'Active', revoke: 'Revoked' } as const;

/** The country's reasons for a change of an approval. */
export const approvalReasons = (event: Pick<RequestEvent, 'cookies'>) => api.call<AuthorisationStatusReason[]>(event.cookies, countryPath('/authorisations/reasons')).catch(() => [] as AuthorisationStatusReason[]);

/** ADR-094: suspend, reinstate or revoke the approval of a case, or answer a request that waits; used by the case and the trip page. */
export const approvalActions = {
	approvalStatus: async ({ request, cookies, locals }: RequestEvent) => {
		const form = await request.formData();
		const { t, status } = i18n(locals.locale);
		const to = statusOf[field(form, 'action') as keyof typeof statusOf];
		try {
			const outcome = await api.call<{ pendingApproval: boolean }>(cookies, countryPath(`/authorisations/${field(form, 'id')}/status`), {
				method: 'POST',
				body: JSON.stringify({ status: to, reasonCode: field(form, 'reasonCode'), note: field(form, 'note') || null, suspendedUntil: to === 'Suspended' ? field(form, 'suspendedUntil') || null : null })
			});
			return { done: outcome?.pendingApproval ? t('approval.asked') : t('auth.done', { number: field(form, 'number'), status: status(to) }) };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	},
	approvalAnswer: async ({ request, cookies, locals }: RequestEvent) => {
		const form = await request.formData();
		const agree = field(form, 'answer') === 'approve';
		try {
			await api.call(cookies, countryPath(`/authorisations/${field(form, 'id')}/request/${agree ? 'approve' : 'cancel'}`), { method: 'POST', body: agree ? undefined : JSON.stringify({ note: field(form, 'note') || null }) });
			return { done: i18n(locals.locale).t(agree ? 'approval.agreed' : 'approval.closed') };
		} catch (e) {
			return fail(400, { error: message(e) });
		}
	}
};
