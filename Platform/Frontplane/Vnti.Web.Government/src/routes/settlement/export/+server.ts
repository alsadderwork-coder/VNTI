import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import { loadSettlement, period } from '#lib/server/report.js';
import { country } from '#lib/server/api.js';
import type { RequestHandler } from './$types';

const cell = (value: unknown) => {
	const text = value === null || value === undefined ? '' : String(value);
	// Quote every cell and neutralise spreadsheet formulas.
	return `"${(/^[=+\-@]/.test(text) ? `'${text}` : text).replace(/"/g, '""')}"`;
};

/** Treasury export (FR-PAY-009): one row per recipient, fee line and account code. Amounts and codes only. */
export const GET: RequestHandler = async ({ locals, cookies, url }) => {
	requireConfiguration(locals);
	const r = await loadSettlement(cookies, (await period(url)).query).catch(onSessionEnd);
	const rows: unknown[][] = [
		['country', 'periodFrom', 'periodTo', 'recipient', 'accountCode', 'feeLine', 'currency', 'collected', 'refunded', 'chargedBack', 'net', 'includedTax', 'exemptions', 'exemptedAmount'],
		...r.lines.map((l) => [r.country, r.from, r.to, l.recipient, l.accountCode, l.lineCode, l.currency, l.collected, l.refunded, l.chargedBack, l.net, l.tax, l.exemptions, l.exemptedAmount])
	];
	const csv = rows.map((row) => row.map(cell).join(',')).join('\r\n');
	return new Response(csv, {
		headers: {
			'content-type': 'text/csv; charset=utf-8',
			'content-disposition': `attachment; filename="vnti-settlement-${country}-${new Date().toISOString().slice(0, 10)}.csv"`
		}
	});
};
