export const statusVariant = (status: string) =>
	({
		Granted: 'success',
		Refused: 'destructive',
		Revoked: 'destructive',
		NotAccepted: 'destructive',
		PaymentRequired: 'warning',
		InformationRequested: 'warning',
		RequiresRelink: 'warning',
		UnderReconsideration: 'warning',
		Active: 'success',
		DuplicateReview: 'warning',
		ContinuityReview: 'warning',
		DocumentReview: 'warning',
		CorrectionRequired: 'destructive',
		Suspended: 'warning',
		Resubmitted: 'info',
		NotForwarded: 'destructive',
		NotApproved: 'destructive',
		Completed: 'success',
		ActionRequired: 'warning'
	})[status] ?? 'secondary';

export const statusLabel = (status: string) => status.replace(/([a-z])([A-Z])/g, '$1 $2');

/** Reads the claims of a credential for display. The signature is checked by verifiers, not here. */
export function credentialClaims(jws: string | null | undefined): Record<string, unknown> | null {
	if (!jws) return null;
	try {
		const payload = jws.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
		return JSON.parse(atob(payload));
	} catch {
		return null;
	}
}
