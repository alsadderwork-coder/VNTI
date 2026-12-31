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

type Evidence = NonNullable<CaseDetail['package']>['evidence'][number];
type Finding = CaseDetail['findings'][number];
type Check = CaseDetail['checks'][number];
export type CheckGroupName = 'passport' | 'person' | 'security' | 'other';

/** One check of the case: what came out, and what this country's rules make of it (ADR-097). A rule without a check of its own stands alone. */
export type CheckRow = { id: string; group: CheckGroupName; chip?: string; evidence?: Evidence; check?: Check; findings: Finding[]; attention: boolean };

/** The checks of the workflow that have a card or a line of their own elsewhere on the page. */
const elsewhere = ['payment', 'cardIssuance', 'riskAssessment', 'requestInformation'];
const evidenceGroup: Record<string, CheckGroupName> = { ChipAuthenticity: 'passport', DocumentAuthenticity: 'passport', DocumentDataMatch: 'passport' };
const checkGroup: Record<string, CheckGroupName> = { screening: 'security', sltd: 'security', chipVerification: 'passport', identityEvidence: 'person', destinationIdentity: 'person' };
const ruleGroup: Record<string, CheckGroupName> = { chipVerified: 'passport', documentValidity: 'passport', providerAccepted: 'person', evidencePassed: 'person' };

/** Where a finding stands: with the check it judges, or on a line of its own. */
const rowOf = (f: Finding) => {
	if (f.kind === 'chipVerified' || f.subject === 'chipVerification') return 'check-chip';
	if (f.kind === 'evidencePassed' && f.subject) return `check-${f.subject}`;
	if ((f.kind === 'checkClear' || f.kind === 'activityPassed') && f.subject) return `check-${f.subject}`;
	return `rule-${f.ruleId}`;
};

/** Every check once, by subject; a group with something to review comes first, and so does the check in it. */
export function checkGroups(d: CaseDetail): { name: CheckGroupName; rows: CheckRow[] }[] {
	const rows = new Map<string, CheckRow>();
	const add = (id: string, group: CheckGroupName, more: Partial<CheckRow> = {}) => {
		const row = rows.get(id) ?? { id, group, findings: [], attention: false };
		rows.set(id, { ...row, ...more });
		return rows.get(id)!;
	};
	if (d.package) {
		const evidence = [...d.package.evidence].sort((a, b) => a.observedAt.localeCompare(b.observedAt));
		add('check-chip', 'passport', { chip: d.package.document.chipStatus, evidence: evidence.findLast((e) => e.kind === 'ChipPassiveAuthentication') });
		for (const e of evidence.filter((x) => x.kind !== 'ChipPassiveAuthentication')) add(`check-${e.kind}`, evidenceGroup[e.kind] ?? 'person', { evidence: e });
	}
	for (const c of latestChecks(d).filter((x) => !elsewhere.includes(x.checkKind))) {
		// The country's own look at the chip stands with the chip.
		if (c.checkKind === 'chipVerification' && rows.has('check-chip')) add('check-chip', 'passport', { check: c });
		else add(`check-${c.checkKind}`, checkGroup[c.checkKind] ?? 'other', { check: c });
	}
	if (d.screeningHits.length) add('check-screening', 'security');
	for (const f of latestFindings(d).findings) add(rowOf(f), rows.get(rowOf(f))?.group ?? (f.kind === 'evidencePassed' && f.subject ? evidenceGroup[f.subject] : undefined) ?? (f.subject ? checkGroup[f.subject] : undefined) ?? ruleGroup[f.kind ?? ''] ?? 'other').findings.push(f);
	for (const row of rows.values()) row.attention = row.findings.some((f) => needsReview(f.outcome)) || row.check?.status === 'Unavailable' || (row.id === 'check-screening' && d.screeningHits.some((h) => h.status === 'Unresolved'));
	const first = (a: { attention: boolean }, b: { attention: boolean }) => Number(b.attention) - Number(a.attention);
	return (['passport', 'person', 'security', 'other'] as const)
		.map((name) => ({ name, rows: [...rows.values()].filter((r) => r.group === name).sort(first) }))
		.filter((g) => g.rows.length)
		.sort((a, b) => first({ attention: a.rows[0].attention }, { attention: b.rows[0].attention }));
}

/** What the officer has to look at, each with the place on the page. After the decision only what is still open. */
export function pointsOf(d: CaseDetail, trips: TripCheckView[]): { href: string }[] {
	const points: { href: string }[] = [];
	const open = !d.decision || d.summary.status === 'UnderReconsideration';
	const hits = d.screeningHits.some((h) => h.status === 'Unresolved');
	if (hits) points.push({ href: '#check-screening' });
	if (open) {
		// A match is already a point; the rule about the same lists would repeat it.
		for (const row of checkGroups(d).flatMap((g) => g.rows).filter((r) => r.attention && !(hits && r.id === 'check-screening'))) points.push({ href: `#${row.id}` });
		if (d.package?.withheldAttachments?.length) points.push({ href: '#files' });
	}
	if ((d.openTaskSteps ?? []).includes('employer-change')) points.push({ href: '#employment' });
	for (const _ of trips.filter((x) => x.status === 'AwaitingOfficer')) points.push({ href: '#travel' });
	return points;
}

type Words = { t: (key: string, values?: Record<string, string | number>) => string; status: (value: string) => string; checkName: (kind: string) => string; nm: (id: string) => string };
export type HistoryEntry = { key: string; at: string; title: string; note: string };

/**
 * ADR-098: what happened on the case in plain words, newest first: its status, the checks and their results, the country
 * rules, the approval and the employer. The steps of the workflow itself, with their codes, are on the page of its run.
 */
export function historyOf(d: CaseDetail, { t, status, checkName, nm }: Words): HistoryEntry[] {
	const by = (actor: string, reason: string | null) => [t('case.history.by', { actor: nm(actor) }), reason].filter(Boolean).join(', ');
	// "round 2" with "Satisfied: 6, ReviewRequired: 1" is written by the workflow after each assessment.
	const rules = (detail: string | null) => (detail ?? '').split(', ').map((x) => x.split(': ')).filter((x) => x.length === 2).map(([outcome, count]) => `${status(outcome)}: ${count}`).join(', ');
	return [
		...d.events.map((e) => ({ at: e.occurredAt, title: status(e.to), note: by(e.actor, e.reason) })),
		...d.checks.map((c) => ({ at: c.completedAt, title: `${checkName(c.checkKind)}: ${status(c.status === 'Unavailable' ? 'Unavailable' : c.resultCode)}`, note: '' })),
		...d.workflowLog.filter((l) => l.stepType === 'policy').map((l) => ({ at: l.occurredAt, title: t('case.history.rules'), note: rules(l.detail) })),
		...d.workflowLog.filter((l) => l.outcome === 'checks run again').map((l) => ({ at: l.occurredAt, title: t('case.history.again'), note: '' })),
		...d.workflowLog.filter((l) => l.outcome === 'failed').map((l) => ({ at: l.occurredAt, title: t('case.history.failed'), note: '' })),
		...(d.authorisationHistory ?? []).map((e) => ({ at: e.occurredAt, title: t('case.history.authorisation', { status: status(e.status) }), note: by(e.actor, e.reason) })),
		...(d.previousEmployers ?? []).map((e) => ({ at: e.replacedAt, title: t('case.employer.changed'), note: '' }))
	]
		.map((e, i) => ({ ...e, key: String(i) }))
		.sort((a, b) => b.at.localeCompare(a.at) || Number(b.key) - Number(a.key));
}

/** "1 day 23 hours", in the reader's language; the largest two units. */
export function duration(ms: number, locale: string) {
	const minutes = Math.max(0, Math.floor(ms / 60000));
	const parts: [number, 'day' | 'hour' | 'minute'][] = [[Math.floor(minutes / 1440), 'day'], [Math.floor(minutes / 60) % 24, 'hour'], [minutes % 60, 'minute']];
	const from = parts.findIndex(([n]) => n > 0);
	const chosen = from < 0 ? [parts[2]] : parts[from][0] > 30 && parts[from][1] === 'day' ? [parts[from]] : parts.slice(from, from + 2).filter(([n]) => n > 0);
	return chosen.map(([n, unit]) => new Intl.NumberFormat(locale === 'ar' ? 'ar-u-nu-latn' : 'en-GB', { style: 'unit', unit, unitDisplay: 'long' }).format(n)).join(' ');
}
