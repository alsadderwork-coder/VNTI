import type { CaseSummary } from '#lib/types.js';

/**
 * What the officer sees as the status of a case (ADR-092, ADR-094): the step of the case, or "Resubmitted" while the
 * traveller's answer waits; after an approval also what happened to the approval, and a request that waits for a supervisor.
 */
export function shownStatuses(c: CaseSummary): string[] {
	const answered = c.resubmittedAt && (c.status === 'InAssessment' || c.status === 'UnderReview');
	const approval = c.approvalStatus && c.approvalStatus !== 'Active' ? c.approvalStatus : null;
	return [answered ? 'Resubmitted' : c.status === 'Granted' && approval ? approval : c.status, ...(c.pendingAction ? ['AwaitingSupervisor'] : [])];
}
