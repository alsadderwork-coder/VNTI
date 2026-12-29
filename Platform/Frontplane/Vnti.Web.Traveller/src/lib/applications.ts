import type { DraftView, SubmissionView } from '#lib/types.js';

// Renewal is offered from the day the expiry reminder goes out (90 days before), or after expiry, and never twice.
const renewFromMs = 90 * 24 * 60 * 60 * 1000;
const closedRenewal = new Set(['NotAccepted', 'Withdrawn', 'Refused']);

/** The country lines of an application that can be renewed. */
export function renewable(sub: SubmissionView, now = Date.now()): DraftView[] {
	const renewing = new Set(sub.applications.filter((d) => d.renewsDraftId && !closedRenewal.has(d.status)).map((d) => d.renewsDraftId));
	return sub.applications.filter((a) => a.role !== 'HomeApproval' && !renewing.has(a.id) && (a.status === 'Expired' || (a.status === 'Granted' && !!a.validUntil && Date.parse(a.validUntil) - now <= renewFromMs)));
}

/** The home country's approval first, then the countries in their order. */
export const inOrder = (applications: DraftView[]): DraftView[] => [...applications].sort((a, b) => Number(b.role === 'HomeApproval') - Number(a.role === 'HomeApproval'));

/** The countries that decide on the application; the first approver only when it stands alone. */
export function countriesOf(sub: SubmissionView): string[] {
	const own = sub.applications.filter((a) => a.role !== 'HomeApproval' && !a.renewsDraftId).map((a) => a.destination);
	return [...new Set(own.length ? own : [sub.firstApprover])];
}

export type Waiting = { kind: 'payment' | 'information' | 'identity' | 'relink' | 'renew'; line: DraftView };

/** What an application waits for from the traveller, for the list of applications (ADR-088). */
export function waitingOf(sub: SubmissionView, now = Date.now()): Waiting[] {
	const waiting: Waiting[] = [];
	for (const line of inOrder(sub.applications)) {
		if (line.status === 'PaymentRequired' && line.checkoutUrl) waiting.push({ kind: 'payment', line });
		else if (line.status === 'InformationRequested' && line.informationRequest) waiting.push({ kind: 'information', line });
		else if (line.identityCheckUrl) waiting.push({ kind: 'identity', line });
		else if (line.status === 'RequiresRelink') waiting.push({ kind: 'relink', line });
	}
	if (sub.open) for (const line of renewable(sub, now)) waiting.push({ kind: 'renew', line });
	return waiting;
}

/** Statuses in which something moves on a country's side, so the page looks again. */
export const moving = new Set(['Submitting', 'Submitted', 'InAssessment', 'UnderReconsideration', 'WaitingForApproval']);

/** ADR-074: colour of the application's sub status. */
export const subVariant = (sub?: string) =>
	({ Approved: 'success', PartiallyApproved: 'warning', Refused: 'destructive', Expired: 'secondary', Withdrawn: 'secondary', ActionNeeded: 'warning', Draft: 'warning', AwaitingPayment: 'warning' })[sub ?? ''] ?? 'secondary';
