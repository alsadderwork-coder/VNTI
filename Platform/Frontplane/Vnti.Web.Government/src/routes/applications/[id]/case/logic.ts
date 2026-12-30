import type { CaseDetail, TripCheckView } from '#lib/types.js';
import { worldCountries } from '@vnti/ui/countries';

/** ADR-090: what the case page works out from the case, apart from how it looks. No business rule: the node decides. */

const alpha2 = new Map(worldCountries);

/** The two-letter code of a passport country code (ICAO Doc 9303 uses three letters); other values stay as they are. */
export const twoLetter = (code: string) => alpha2.get(code) ?? code;

export const ageOn = (birth: string, today = new Date()) => {
	const [y, m, day] = birth.split('-').map(Number);
	const had = today.getMonth() + 1 > m || (today.getMonth() + 1 === m && today.getDate() >= day);
	return today.getFullYear() - y - (had ? 0 : 1);
};

const severity: Record<string, number> = { NotSatisfied: 0, ReviewRequired: 1, Unknown: 2, Satisfied: 3 };
export const rank = (outcome: string) => severity[outcome] ?? 2;
export const needsReview = (outcome: string) => outcome === 'NotSatisfied' || outcome === 'ReviewRequired';

/** The findings of the latest assessment round, those that need the officer first. */
export function latestFindings(d: CaseDetail) {
	const round = Math.max(0, ...d.findings.map((f) => f.round));
	return { round, findings: d.findings.filter((f) => f.round === round).sort((a, b) => rank(a.outcome) - rank(b.outcome)) };
}

/** The latest run of each check, in the order the checks first ran. */
export function latestChecks(d: CaseDetail) {
	const by = new Map<string, CaseDetail['checks'][number]>();
	for (const c of [...d.checks].sort((a, b) => a.completedAt.localeCompare(b.completedAt))) by.set(c.checkKind, c);
	return [...by.values()];
}

export const screeningKinds = ['screening', 'sltd'];

export type StepState = 'done' | 'attention' | 'current' | 'next';
export type StepName = 'received' | 'watchlists' | 'lost' | 'rules' | 'risk' | 'review' | 'card' | 'closed';

/**
 * The steps this case goes through, read from what is recorded. While the case is still being assessed the usual steps
 * are shown as coming; afterwards a step that this country's workflow does not have is left out.
 */
export function stepsOf(d: CaseDetail): { name: StepName; state: StepState }[] {
	const s = d.summary.status;
	const early = ['Received', 'AwaitingPayment', 'InAssessment'].includes(s);
	const reviewing = ['UnderReview', 'UnderReconsideration', 'InformationRequested'].includes(s);
	const checks = latestChecks(d);
	const steps: { name: StepName; state: StepState }[] = [{ name: 'received', state: 'done' }];
	const check = (name: StepName, kind: string, attention: boolean) => {
		const run = checks.find((c) => c.checkKind === kind);
		if (run) steps.push({ name, state: attention || run.status === 'Unavailable' ? 'attention' : 'done' });
		else if (early) steps.push({ name, state: 'next' });
	};
	check('watchlists', 'screening', d.screeningHits.some((h) => h.status === 'Unresolved' || h.status === 'Confirmed'));
	const lost = checks.find((c) => c.checkKind === 'sltd');
	check('lost', 'sltd', !!lost && lost.resultCode.toLowerCase().includes('match'));
	if (d.findings.length) steps.push({ name: 'rules', state: (!d.decision || s === 'UnderReconsideration') && latestFindings(d).findings.some((f) => needsReview(f.outcome)) ? 'attention' : 'done' });
	else if (early) steps.push({ name: 'rules', state: 'next' });
	if (d.risk) steps.push({ name: 'risk', state: 'done' });
	if (d.decision?.automated !== true) steps.push({ name: 'review', state: reviewing ? 'current' : d.decision ? 'done' : 'next' });
	if (d.authorisation) steps.push({ name: 'card', state: 'done' });
	else if (s === 'Refused' || s === 'Withdrawn') steps.push({ name: 'closed', state: 'done' });
	else steps.push({ name: 'card', state: 'next' });
	return steps;
}

export type Point = { kind: 'hit' | 'finding' | 'unavailable' | 'withheld' | 'employer' | 'trip'; href: string; finding?: CaseDetail['findings'][number]; check?: string; count?: number };

/** What the officer has to look at. After the decision only what is still open. */
export function pointsOf(d: CaseDetail, trips: TripCheckView[]): Point[] {
	const points: Point[] = [];
	const open = !d.decision || d.summary.status === 'UnderReconsideration';
	const hits = d.screeningHits.filter((h) => h.status === 'Unresolved').length;
	if (hits) points.push({ kind: 'hit', href: '#screening', count: hits });
	if ((d.openTaskSteps ?? []).includes('employer-change')) points.push({ kind: 'employer', href: '#employment' });
	const waiting = trips.filter((x) => x.status === 'AwaitingOfficer').length;
	if (waiting) points.push({ kind: 'trip', href: '#travel', count: waiting });
	if (open) {
		// A match already stands above as its own point; the rule about the same lists would repeat it.
		for (const finding of latestFindings(d).findings.filter((f) => needsReview(f.outcome) && !(hits && f.kind === 'checkClear' && f.subject === 'screening'))) points.push({ kind: 'finding', href: '#rules', finding });
		for (const c of latestChecks(d).filter((x) => x.status === 'Unavailable')) points.push({ kind: 'unavailable', href: screeningKinds.includes(c.checkKind) ? '#screening' : '#identity', check: c.checkKind });
		if (d.package?.withheldAttachments?.length) points.push({ kind: 'withheld', href: '#files', count: d.package.withheldAttachments.length });
	}
	return points;
}

/** "1 day 23 hours", in the reader's language; the largest two units. */
export function duration(ms: number, locale: string) {
	const minutes = Math.max(0, Math.floor(ms / 60000));
	const parts: [number, 'day' | 'hour' | 'minute'][] = [[Math.floor(minutes / 1440), 'day'], [Math.floor(minutes / 60) % 24, 'hour'], [minutes % 60, 'minute']];
	const from = parts.findIndex(([n]) => n > 0);
	const chosen = from < 0 ? [parts[2]] : parts[from][0] > 30 && parts[from][1] === 'day' ? [parts[from]] : parts.slice(from, from + 2).filter(([n]) => n > 0);
	return chosen.map(([n, unit]) => new Intl.NumberFormat(locale === 'ar' ? 'ar-u-nu-latn' : 'en-GB', { style: 'unit', unit, unitDisplay: 'long' }).format(n)).join(' ');
}
