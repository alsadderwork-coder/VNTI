import { onSessionEnd } from '#lib/server/guard.js';
import { requireConfiguration } from '#lib/server/supervisor.js';
import { loadReport, period } from '#lib/server/report.js';
import { country } from '#lib/server/api.js';
import type { RequestHandler } from './$types';

const cell = (value: unknown) => {
	const text = value === null || value === undefined ? '' : String(value);
	// Quote every cell and neutralise spreadsheet formulas.
	return `"${(/^[=+\-@]/.test(text) ? `'${text}` : text).replace(/"/g, '""')}"`;
};

/** Period report as CSV (FR-ADM-004): counts only, this destination only. */
export const GET: RequestHandler = async ({ locals, cookies, url }) => {
	requireConfiguration(locals);
	const r = await loadReport(cookies, (await period(url)).query).catch(onSessionEnd);
	const rows: unknown[][] = [
		['section', 'item', 'value'],
		['period', 'from', r.from],
		['period', 'to', r.to],
		['period', 'generatedAt', r.generatedAt],
		['applications', 'received', r.applicationsReceived],
		...r.applicationsByStatus.map((x) => ['applications by status', x.key, x.count]),
		...r.applicationsByProduct.map((x) => ['applications by product', x.key, x.count]),
		...r.decisions.map((x) => ['decisions', x.key, x.count]),
		['processing time (hours)', 'decided', r.processingTime.decided],
		['processing time (hours)', 'average', r.processingTime.averageHours],
		['processing time (hours)', 'median', r.processingTime.medianHours],
		['processing time (hours)', 'p90', r.processingTime.p90Hours],
		['queue', 'open tasks', r.queue.openTasks],
		['queue', 'unclaimed', r.queue.unclaimed],
		['queue', 'oldest age (hours)', r.queue.oldestAgeHours],
		['external checks', 'applications in assessment', r.pendingExternalChecks],
		...r.payments.map((x) => ['payments', x.key, x.count]),
		...r.credentials.map((x) => ['credentials', x.key, x.count]),
		...r.integrations.flatMap((i) => [
			['integration ' + i.checkKind, 'completed', i.completed],
			['integration ' + i.checkKind, 'unavailable', i.unavailable]
		]),
		...(r.targets ?? []).flatMap((row) => [
			['target', `${row.tier} decided`, row.decided],
			['target', `${row.tier} within target`, row.withinTarget],
			['target', `${row.tier} open overdue`, row.openOverdue]
		]),
		['messaging', 'pending', r.messaging.pending],
		['messaging', 'retrying', r.messaging.retrying],
		['messaging', 'parked', r.messaging.parked]
	];
	const body = rows.map((row) => row.map(cell).join(',')).join('\r\n');
	return new Response(body, {
		headers: {
			'content-type': 'text/csv; charset=utf-8',
			'content-disposition': `attachment; filename="vnti-${country.toLowerCase()}-report.csv"`
		}
	});
};
