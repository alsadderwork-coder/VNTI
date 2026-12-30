import type { CountryFormSummary } from '#lib/forms/types.js';
import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requireCaseworker } from '#lib/server/supervisor.js';
import { queueUrl } from '#lib/server/queue.js';
import type { CaseDetail, CaseTravel, CrossBorderView, RequestableDocument, StaffRef, TripCheckView, WorkflowActions } from '#lib/types.js';
import { P, mayDecide, permissionsOf } from '#lib/permissions.js';
import { approvalActions, approvalReasons as reasonsOf } from '#lib/server/approval.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	const account = requireCaseworker(locals);
	const [detail, crossBorder, trips, travel] = await Promise.all([
		api.call<CaseDetail>(cookies, countryPath(`/applications/${params.id}`)),
		api.call<CrossBorderView[]>(cookies, countryPath(`/applications/${params.id}/cross-border-requests`)),
		// ADR-041: pre-travel checks of trips the traveller declared; an older node without the endpoint shows none.
		api.call<TripCheckView[]>(cookies, countryPath(`/applications/${params.id}/trips`)).catch(() => [] as TripCheckView[]),
		// ADR-090: bookings, airline events and crossings of the case; without them the page shows the declared trips alone.
		api.call<CaseTravel>(cookies, countryPath(`/applications/${params.id}/travel`)).catch(() => null)
	]).catch(onSessionEnd);
	const held = permissionsOf(account);
	// ADR-092: whether the checks can run again, and whether they run now.
	const workflow = await api.call<WorkflowActions>(cookies, countryPath(`/applications/${params.id}/workflow/actions`)).catch(() => null);
	const canRunAgain = held.has(P.workflowControl);
	const canDecideTrips = mayDecide(account, detail.summary.kind);
	// ADR-094: the reasons for suspending, reinstating or revoking, when this person sees an approval that can change.
	const approvalReasons = detail.approvalActions ? await reasonsOf({ cookies }) : [];
	// OP item 7: a supervisor can give the open task to someone who may take it.
	const assignees =
		held.has(P.applicationsSupervise) && detail.summary.openTaskId
			? await api.call<StaffRef[]>(cookies, countryPath(`/applications/${params.id}/assignees`)).catch(() => [] as StaffRef[])
			: [];
	// ADR-071: the forms an officer may attach to a request for information.
	const rfiForms = canDecideTrips
		? await api.call<CountryFormSummary[]>(cookies, countryPath('/information-request-forms')).catch(() => [] as CountryFormSummary[])
		: [];
	// Ahmad 23 December 2026: the documents to ask for come from the country's lookup, with five additional ones.
	const rfiDocuments = canDecideTrips
		? await api.call<RequestableDocument[]>(cookies, countryPath('/information-request-documents')).catch(() => [] as RequestableDocument[])
		: [];
	return { detail, crossBorder, trips, travel, workflow, canRunAgain, me: account.id, canDecideTrips, approvalReasons, assignees, rfiForms, rfiDocuments, queue: queueUrl(cookies) };
};

async function post(cookies: Parameters<typeof api.call>[0], path: string, body: unknown, done: string) {
	try {
		await api.call(cookies, countryPath(path), { method: 'POST', body: JSON.stringify(body ?? {}) });
		return { done };
	} catch (error) {
		return fail(400, { error: message(error) });
	}
}

/**
 * An action that ends the officer's work on the case goes back to the table they came from, with its filters; the layout
 * shows `done` as a notice there (Ahmad 23 December 2026). A refusal stays on the case.
 */
async function postAndLeave(cookies: Parameters<typeof api.call>[0], path: string, body: unknown, done: string) {
	const result = await post(cookies, path, body, done);
	if (!('done' in result)) return result;
	redirect(303, queueUrl(cookies, done));
}

export const actions: Actions = {
	// ADR-028: the traveller changed the employer this destination holds; the officer records the review.
	employerReview: async ({ request, cookies, params }) => {
		const form = await request.formData();
		return postAndLeave(cookies, `/applications/${params.id}/employer-review`, { reason: String(form.get('reason') ?? '').trim() }, 'case.employer.done');
	},
	// ADR-092: every check once more; the case stays with this officer, who sees the new result beside the earlier one.
	runAgain: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		return post(cookies, `/applications/${params.id}/workflow/run-again`, { reason: String(form.get('reason') ?? '').trim() }, i18n(locals.locale).t('case.done.runAgain'));
	},
	...approvalActions,
	claim: ({ cookies, params, locals }) => post(cookies, `/applications/${params.id}/claim`, undefined, i18n(locals.locale).t('case.done.claimed')),
	decide: async ({ request, cookies, params }) => {
		const form = await request.formData();
		return postAndLeave(
			cookies,
			`/applications/${params.id}/decision`,
			{
				outcome: form.get('outcome'),
				reasonCode: String(form.get('reasonCode') ?? '').trim(),
				reasonText: String(form.get('reasonText') ?? '').trim() || null,
				travellerNote: String(form.get('travellerNote') ?? '').trim() || null,
				noteForCountries: String(form.get('noteForCountries') ?? '').trim() || null
			},
			'case.done.decided'
		);
	},
	resolveHit: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		return post(
			cookies,
			`/applications/${params.id}/screening-hits/${form.get('hitId')}/resolve`,
			{ resolution: form.get('resolution'), reason: String(form.get('reason') ?? '').trim() },
			i18n(locals.locale).t('case.done.hitResolved')
		);
	},
	// OP item 7: the holder releases their own claim; a supervisor releases anyone's with a reason.
	release: async ({ request, cookies, params }) => {
		const form = await request.formData();
		const reason = String(form.get('reason') ?? '').trim();
		return postAndLeave(cookies, `/applications/${params.id}/release`, reason ? { reason } : {}, 'case.done.released');
	},
	reassign: async ({ request, cookies, params }) => {
		const form = await request.formData();
		return postAndLeave(cookies, `/applications/${params.id}/reassign`, { accountId: String(form.get('accountId') ?? ''), reason: String(form.get('reason') ?? '').trim() }, 'case.done.reassigned');
	},
	signal: async ({ request, cookies, params, locals }) => {
		const form = await request.formData();
		const name = String(form.get('event') ?? '').trim();
		return post(cookies, `/applications/${params.id}/workflow/events`, { event: name }, i18n(locals.locale).t('case.done.signalled', { event: name }));
	},
	rfi: async ({ request, cookies, params }) => {
		const form = await request.formData();
		return postAndLeave(
			cookies,
			`/applications/${params.id}/information-requests`,
			{
				question: String(form.get('question') ?? '').trim(),
				respondWithinDays: Number(form.get('days')) || null,
				// ADR-071: the documents to upload, each required or optional, and an optional form.
				documents: form.getAll('document').map((code) => ({ name: String(code), code: String(code), required: !form.getAll('documentOptional').includes(code) })),
				formCode: String(form.get('formCode') ?? '') || null
			},
			'case.done.rfi'
		);
	}
};
