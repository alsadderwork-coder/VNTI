export const statusVariant = (status: string) =>
	({
		Granted: 'success',
		Active: 'success',
		Satisfied: 'success',
		passed: 'success',
		failed: 'destructive',
		review: 'warning',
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
		Resubmitted: 'warning',
		AwaitingSupervisor: 'warning',
		Unknown: 'secondary'
	})[status] ?? 'secondary';



export const dimensions = ['Identity', 'Biometric', 'SecurityCompliance', 'Financial', 'ImmigrationTravel'] as const;
