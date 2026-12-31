import type { DraftView, SubmissionView } from '#lib/types.js';

// Renewal is offered from the day the expiry reminder goes out (90 days before), or after expiry, and never twice.
const renewFromMs = 90 * 24 * 60 * 60 * 1000;
const closedRenewal = new Set(['NotAccepted', 'Withdrawn', 'Refused']);

/** The approvals a renewal was already asked for. */
const renewing = (sub: SubmissionView) => new Set(sub.applications.filter((d) => d.renewsDraftId && !closedRenewal.has(d.status)).map((d) => d.renewsDraftId));

/** The country lines of an application that can be renewed. */
export function renewable(sub: SubmissionView, now = Date.now()): DraftView[] {
	const renewed = renewing(sub);
	return sub.applications.filter((a) => a.role !== 'HomeApproval' && !renewed.has(a.id) && (a.status === 'Expired' || (a.status === 'Granted' && !!a.validUntil && Date.parse(a.validUntil) - now <= renewFromMs)));
}

/** ADR-098: the day renewal opens for the approval that ends first; null when one can be renewed already or none is valid. */
export function renewalOpens(sub: SubmissionView, now = Date.now()): string | null {
	if (!sub.open || renewable(sub, now).length) return null;
	const renewed = renewing(sub);
	const ends = sub.applications.filter((a) => !renewed.has(a.id) && a.role !== 'HomeApproval' && a.status === 'Granted' && a.validUntil).map((a) => Date.parse(a.validUntil!));
	const opens = Math.min(...ends) - renewFromMs;
	return ends.length && opens > now ? new Date(opens).toISOString() : null;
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
export const moving = new Set(['Submitting', 'Submitted', 'InAssessment', 'Resubmitted', 'UnderReconsideration', 'WaitingForApproval']);

/** ADR-074: colour of the application's sub status. */
export const subVariant = (sub?: string) =>
	({ Approved: 'success', PartiallyApproved: 'warning', Refused: 'destructive', Expired: 'secondary', Withdrawn: 'secondary', ActionNeeded: 'warning', Draft: 'warning', AwaitingPayment: 'warning' })[sub ?? ''] ?? 'secondary';

export type ApprovalChange = { kind: 'suspended' | 'revoked' | 'reinstated'; line: DraftView };

/** ADR-094: approvals a country suspended, revoked or made valid again, said on the list and on the application. */
export function approvalChanges(sub: SubmissionView): ApprovalChange[] {
	return inOrder(sub.applications).flatMap((line): ApprovalChange[] =>
		line.status === 'Suspended' ? [{ kind: 'suspended', line }] : line.status === 'Revoked' ? [{ kind: 'revoked', line }] : line.status === 'Granted' && line.reinstatedAt ? [{ kind: 'reinstated', line }] : []
	);
}

export const approvalText = ({ kind, line }: ApprovalChange, t: (key: string, values?: Record<string, string | number>) => string, country: (code: string) => string, date: (value: string) => string) =>
	kind === 'suspended' && line.suspendedUntil
		? t('applications.approval.suspendedUntil', { country: country(line.destination), when: date(line.suspendedUntil) })
		: t(`applications.approval.${kind}`, { country: country(line.destination) });
