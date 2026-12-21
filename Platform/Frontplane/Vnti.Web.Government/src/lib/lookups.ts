/** ADR-072: the country's lookup library (after AMAN's System > Lookups). */
export type LocalText = Record<string, string>;

export type LookupSummary = { code: string; name: LocalText; items: number; activeItems: number; usedBy: string[]; updatedBy: string; updatedAt: string };

export type LookupItem = { id: string; code: string; label: LocalText; sortIndex: number; activeFrom: string; activeTo: string | null; active: boolean; updatedBy: string; updatedAt: string };

export type LookupView = { code: string; name: LocalText; items: LookupItem[]; usedBy: string[]; createdBy: string; createdAt: string; updatedBy: string; updatedAt: string };

export type LookupImportResult = { created: string[]; merged: string[]; skipped: string[] };

/** Active items per lookup code, in order: what a form preview offers. */
export type ActiveLookups = Record<string, { code: string; label: LocalText }[]>;

/** A date input (yyyy-mm-dd) as the start of that UTC day. */
export const dayStart = (value: string) => (value ? `${value}T00:00:00Z` : null);

/** A date input as the end of that UTC day (stored as the next day's start, exclusive), so the chosen day still counts. */
export function dayEnd(value: string): string | null {
	if (!value) return null;
	const next = new Date(`${value}T00:00:00Z`);
	next.setUTCDate(next.getUTCDate() + 1);
	return next.toISOString();
}

/** An instant back to the date input: an exclusive end shows the last day it counts. */
export function toDay(iso: string | null | undefined, end = false): string {
	if (!iso) return '';
	const d = new Date(iso);
	if (end) d.setUTCMilliseconds(d.getUTCMilliseconds() - 1);
	return d.toISOString().slice(0, 10);
}
