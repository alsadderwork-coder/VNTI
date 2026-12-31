/** ADR-093: a finding of a trip in plain language; a code this portal does not know is shown as it is. */
export function tripReason(code: string, t: (key: never) => string) {
	const key = `trip.reason.${code}`;
	const text = t(key as never);
	return text === key ? code : text;
}

export const tripVariant = (state: string) => ({ Clear: 'success', ActionNeeded: 'destructive', PassportChanged: 'destructive', NoAnswerInTime: 'outline', WaitingEntryRight: 'outline', Cancelled: 'outline' })[state] ?? 'warning';
