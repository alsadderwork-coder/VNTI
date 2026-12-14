export const statusVariant = (status: string) =>
	({
		Granted: 'success',
		Active: 'success',
		Satisfied: 'success',
		Clear: 'success',
		clear: 'success',
		match: 'destructive',
		possibleMatch: 'warning',
		Refused: 'destructive',
		Revoked: 'destructive',
		NotSatisfied: 'destructive',
		Match: 'destructive',
		Suspended: 'warning',
		AwaitingPayment: 'warning',
		InformationRequested: 'warning',
		ReviewRequired: 'warning',
		PossibleMatch: 'warning',
		RequiresRelink: 'warning',
		UnderReconsideration: 'warning',
		UnderReview: 'default',
		Unknown: 'secondary'
	})[status] ?? 'secondary';

export const label = (value: string | null | undefined) => (value ?? '').replace(/([a-z])([A-Z])/g, '$1 $2');

export const when = (value: string | null | undefined) => (value ? new Date(value).toLocaleString() : '');

export const dimensions = ['Identity', 'Biometric', 'SecurityCompliance', 'Financial', 'ImmigrationTravel'] as const;
