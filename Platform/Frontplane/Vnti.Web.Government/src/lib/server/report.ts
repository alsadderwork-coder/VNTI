import type { Cookies } from '@sveltejs/kit';
import { api, countryPath } from './api.js';
import type { NodeReport, SettlementReport } from '#lib/types.js';

/** Dates from the query string (yyyy-mm-dd); the end date is inclusive. */
export function period(url: URL) {
	const from = url.searchParams.get('from') ?? '';
	const to = url.searchParams.get('to') ?? '';
	const query = new URLSearchParams();
	if (from) query.set('from', new Date(`${from}T00:00:00Z`).toISOString());
	if (to) query.set('to', new Date(new Date(`${to}T00:00:00Z`).getTime() + 86_400_000).toISOString());
	return { from, to, query: query.toString() };
}

export const loadReport = (cookies: Cookies, query: string) =>
	api.call<NodeReport>(cookies, countryPath(`/reports/operations${query ? `?${query}` : ''}`));

export const loadSettlement = (cookies: Cookies, query: string) =>
	api.call<SettlementReport>(cookies, countryPath(`/reports/settlement${query ? `?${query}` : ''}`));
