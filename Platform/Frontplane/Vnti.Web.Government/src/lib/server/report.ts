import type { Cookies } from '@sveltejs/kit';
import { api, countryPath } from './api.js';
import type { NodeReport, SettlementReport } from '#lib/types.js';
import { defaultRange } from '@vnti/ui/date-range';
import { listRange } from './range.js';

/**
 * OP item 1: the period from the query string (yyyy-mm-dd, the country's local days, To inclusive). Opening the page
 * shows the last 30 days. A bad range is shown under the fields and the report keeps the default range; the API checks
 * the same rules again (400).
 */
export async function period(url: URL) {
	const { range, valid } = await listRange(url);
	const used = valid ? range : { ...range, ...defaultRange(range.today) };
	const query = new URLSearchParams({ from: used.from, to: used.to });
	return { from: range.from, to: range.to, range, query: query.toString() };
}

export const loadReport = (cookies: Cookies, query: string) =>
	api.call<NodeReport>(cookies, countryPath(`/reports/operations${query ? `?${query}` : ''}`));

export const loadSettlement = (cookies: Cookies, query: string) =>
	api.call<SettlementReport>(cookies, countryPath(`/reports/settlement${query ? `?${query}` : ''}`));
