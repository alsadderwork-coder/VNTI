import { ApiError } from '@vnti/bff';
import { loadBranding } from '@vnti/ui/branding';
import { apiRangeCodes, rangeFromUrl, type RangeErrors } from '@vnti/ui/date-range';

/**
 * OP item 1: the date range of a list page from its address, in the country's local days (its time zone comes with the
 * branding). Opening the page with no range shows the last 30 days. `query` holds from/to for the API, only when valid.
 */
export async function listRange(url: URL, future = false, open = false) {
	const branding = await loadBranding(process.env.NODE_API_URL ?? 'http://localhost:5201');
	const range = rangeFromUrl(url, branding?.timeZone, future);
	// ADR-098: a list of waiting work shows it whatever its age, until days are chosen.
	if (open && !url.searchParams.get('from') && !url.searchParams.get('to')) return { range: { from: '', to: '', today: range.today, errors: {} as RangeErrors }, valid: true, from: '', to: '' };
	return { range: { from: range.from, to: range.to, today: range.today, errors: range.errors as RangeErrors }, valid: range.valid, from: range.from, to: range.to };
}

/** The API refused the range (400 with a date code): the message goes under the field, the list stays empty. */
export function rangeRefusal(error: unknown): RangeErrors | null {
	return error instanceof ApiError && error.status === 400 && error.code && apiRangeCodes[error.code] ? apiRangeCodes[error.code] : null;
}
