/**
 * OP item 1 (BRD-002 BR-GOV-04): the From/To range of every search and list page. Dates are the country's local days
 * (yyyy-mm-dd, To inclusive). From not after To, neither after today, both needed once one is given, at most one year.
 * The page checks first and shows the message under the field; the API checks again and answers 400.
 */
export const defaultDays = 30;
export const maxDays = 366;

export type RangeProblem = 'incomplete' | 'fromFuture' | 'toFuture' | 'reversed' | 'tooLong' | 'invalid';
export type RangeErrors = { from?: RangeProblem; to?: RangeProblem };

const iso = /^\d{4}-\d{2}-\d{2}$/;
const day = (text: string) => Date.parse(`${text}T00:00:00Z`) / 86_400_000;

/** Today in the country's zone (IANA name; UTC when unknown). */
export function todayIn(timeZone?: string | null, now = new Date()): string {
	try {
		return new Intl.DateTimeFormat('en-CA', { timeZone: timeZone || 'UTC', year: 'numeric', month: '2-digit', day: '2-digit' }).format(now);
	} catch {
		return now.toISOString().slice(0, 10);
	}
}

export function addDays(text: string, days: number): string {
	return new Date((day(text) + days) * 86_400_000).toISOString().slice(0, 10);
}

/** The last 30 local days, today included. */
export function defaultRange(today: string) {
	return { from: addDays(today, -(defaultDays - 1)), to: today };
}

/** ADR-093: arrival days, today to one month ahead. */
export function arrivalRange(today: string) {
	const [y, m, d] = today.split('-').map(Number);
	const last = new Date(Date.UTC(y, m + 1, 0)).getUTCDate();
	return { from: today, to: new Date(Date.UTC(y, m, Math.min(d, last))).toISOString().slice(0, 10) };
}

/** @param future days after today are allowed (a list of what is still to come). */
export function checkRange(from: string, to: string, today: string, future = false): RangeErrors {
	if (!from && !to) return {};
	if (!from) return { from: 'incomplete' };
	if (!to) return { to: 'incomplete' };
	if (!iso.test(from) || Number.isNaN(day(from))) return { from: 'invalid' };
	if (!iso.test(to) || Number.isNaN(day(to))) return { to: 'invalid' };
	if (!future && from > today) return { from: 'fromFuture' };
	if (!future && to > today) return { to: 'toFuture' };
	if (from > to) return { from: 'reversed' };
	if (day(to) - day(from) + 1 > maxDays) return { to: 'tooLong' };
	return {};
}

/**
 * Reads the range from the page address for a list load: missing both = the default range; a bad range is reported
 * (the list is not loaded with it) so the page shows the message under the field.
 */
export function rangeFromUrl(url: URL, timeZone?: string | null, future = false) {
	const today = todayIn(timeZone);
	const given = url.searchParams.has('from') || url.searchParams.has('to');
	const range = given ? { from: url.searchParams.get('from') ?? '', to: url.searchParams.get('to') ?? '' } : future ? arrivalRange(today) : defaultRange(today);
	const errors = checkRange(range.from, range.to, today, future);
	return { ...range, today, errors, valid: !errors.from && !errors.to };
}

/** The API's codes for a refused range, mapped to the page's message keys. */
export const apiRangeCodes: Record<string, RangeErrors> = {
	'date-range-incomplete': { from: 'incomplete' },
	'date-from-future': { from: 'fromFuture' },
	'date-to-future': { to: 'toFuture' },
	'date-range-reversed': { from: 'reversed' },
	'date-range-too-long': { to: 'tooLong' },
	'date-from-invalid': { from: 'invalid' },
	'date-to-invalid': { to: 'invalid' }
};
