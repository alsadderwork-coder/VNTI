/**
 * Workflow steps of a product definition, as the node reads them (ProductDefinition.cs, WorkflowStep).
 * Pure helpers for the visual designer: layout, edits and a few local checks. The node's validation
 * on save stays authoritative; these checks only point at problems while editing.
 */
export const STEP_TYPES = ['activity', 'externalCheck', 'policy', 'branch', 'humanTask', 'autoGrant', 'timer', 'waitForEvent', 'parallel', 'http', 'notification', 'block', 'end'] as const;
export type StepType = (typeof STEP_TYPES)[number];
export const ACTIVITIES = ['screening', 'sltd', 'chipVerification', 'identityEvidence', 'financialEvidence', 'payment', 'destinationIdentity', 'cardIssuance'] as const;
export const CHECKS = ['screening', 'sltd'] as const;

/** A rule of a condition tree (ADR-038 C5): field, operator and a value or list of values. */
export type ConditionRule = { field: string; operator: string; value?: string | null; values?: string[] | null };
export type ConditionGroup = { combine: 'and' | 'or'; rules?: ConditionRule[]; groups?: ConditionGroup[] };
export type BranchCase = { label: string; condition: ConditionGroup; next: string };
export type HumanOutcome = { outcome: 'grant' | 'refuse' | 'requestInformation'; when?: ConditionGroup | null };
export type HttpField = { name: string; fact: string };
export type HttpOutput = { name: string; path: string };
export type HttpStepConfig = { connection: string; method: 'GET' | 'POST' | 'PUT'; path: string; body?: HttpField[]; outputs?: HttpOutput[]; successCodes?: number[] };

export type Step = {
	id: string;
	type: StepType | string;
	name?: string;
	description?: string;
	cases?: BranchCase[];
	outcomes?: HumanOutcome[];
	dueHours?: number;
	/** ADR-092: the checks run again from this step. */
	firstCheck?: boolean;
	http?: HttpStepConfig;
	notification?: { message: string; recipients?: string; officerRole?: string };
	block?: string;
	blockVersion?: number;
	/** OP item 29: a one-off copy of a block's steps, edited only in this workflow. */
	inline?: Step[] | null;
	/** OP item 28: a catalogue activity's version (latest published when absent). */
	activityVersion?: number;
	/** ADR-069: the library risk matrix a riskAssessment step runs (the country default when absent), and its pinned version. */
	riskMatrix?: string | null;
	riskMatrixVersion?: number | null;
	request?: { question: string; respondWithinDays: number; documents?: { name: string; required: boolean }[] | null; formCode?: string | null };
	next?: string;
	check?: string;
	when?: string;
	then?: string;
	else?: string;
	role?: string;
	activity?: string;
	minutes?: number;
	event?: string;
	timeoutMinutes?: number;
	onTimeout?: string;
	branches?: string[];
	join?: string;
};

export type EdgeKind = 'next' | 'then' | 'else' | 'timeout' | 'branch' | 'join' | 'case';

/** The links of a step, mirroring WorkflowStep.Targets(). */
export function targets(step: Step): { kind: EdgeKind; to: string | undefined; label?: string }[] {
	switch (step.type) {
		case 'branch':
			if (step.cases?.length) return [...step.cases.map((c) => ({ kind: 'case' as const, to: c.next, label: c.label })), { kind: 'else', to: step.else }];
			return [
				{ kind: 'then', to: step.then },
				{ kind: 'else', to: step.else }
			];
		case 'autoGrant':
			return step.else ? [{ kind: 'next', to: step.next }, { kind: 'else', to: step.else }] : [{ kind: 'next', to: step.next }];
		case 'end':
			return [];
		case 'parallel':
			return [...(step.branches ?? []).map((to) => ({ kind: 'branch' as const, to })), { kind: 'join', to: step.join }];
		case 'waitForEvent':
			return step.timeoutMinutes ? [{ kind: 'next', to: step.next }, { kind: 'timeout', to: step.onTimeout }] : [{ kind: 'next', to: step.next }];
		default:
			return [{ kind: 'next', to: step.next }];
	}
}

/** A short line under the step id. */
export function summary(step: Step): string {
	switch (step.type) {
		case 'activity':
			return step.activity ?? '';
		case 'externalCheck':
			return step.check ?? '';
		case 'branch':
			if (step.cases?.length) return step.cases.map((c) => c.label).join(' / ');
			return step.when === 'activityPassed' ? `${step.activity ?? '?'} passed` : step.when === 'firstVisit' ? 'first-time visitor' : (step.when ?? '');
		case 'humanTask':
			return step.role ?? '';
		case 'timer':
			return step.minutes ? `${step.minutes} min` : '';
		case 'waitForEvent':
			return `${step.event ?? '?'}${step.timeoutMinutes ? `, ${step.timeoutMinutes} min` : ''}`;
		case 'parallel':
			return step.join ? `join ${step.join}` : '';
		case 'http':
			return step.http ? `${step.http.method} ${step.http.connection}${step.http.path}` : '';
		case 'notification':
			return step.notification?.message ?? '';
		case 'block':
			return step.inline?.length ? `${step.block ?? 'block'} (one-off)` : step.block ? `${step.block} v${step.blockVersion ?? '?'}` : '';
		default:
			return '';
	}
}

const NODE_W = 170;
const NODE_H = 46;
const GAP_X = 28;
const GAP_Y = 58;
const PAD = 40;

/**
 * Rows by longest path from the first step, so every link points down. Relaxation stops after one pass
 * per step, so a cycle (which the node rejects) still draws. Steps the first step cannot reach go last.
 */
export function layout(steps: Step[]) {
	const ids = new Set(steps.map((s) => s.id));
	const depth = new Map<string, number>();
	if (steps.length) depth.set(steps[0].id, 0);
	for (let pass = 0; pass < steps.length; pass++) {
		let changed = false;
		for (const s of steps) {
			const d = depth.get(s.id);
			if (d === undefined) continue;
			for (const { to } of targets(s)) {
				if (to && ids.has(to) && (depth.get(to) ?? -1) < d + 1 && d + 1 < steps.length) {
					depth.set(to, d + 1);
					changed = true;
				}
			}
		}
		if (!changed) break;
	}
	const reached = Math.max(-1, ...depth.values());
	steps.forEach((s) => depth.has(s.id) || depth.set(s.id, reached + 1));

	const rows = new Map<number, Step[]>();
	for (const s of steps) rows.set(depth.get(s.id)!, [...(rows.get(depth.get(s.id)!) ?? []), s]);
	const widest = Math.max(1, ...[...rows.values()].map((r) => r.length));
	const width = PAD * 2 + widest * NODE_W + (widest - 1) * GAP_X;
	const rowCount = rows.size ? Math.max(...rows.keys()) + 1 : 0;
	const height = PAD * 2 + rowCount * NODE_H + Math.max(0, rowCount - 1) * GAP_Y;

	const pos = new Map<string, { x: number; y: number }>();
	const nodes = steps.map((step, index) => {
		const row = depth.get(step.id)!;
		const members = rows.get(row)!;
		const rowWidth = members.length * NODE_W + (members.length - 1) * GAP_X;
		const x = (width - rowWidth) / 2 + members.indexOf(step) * (NODE_W + GAP_X);
		const y = PAD + row * (NODE_H + GAP_Y);
		pos.set(step.id, { x, y });
		return { step, x, y, first: index === 0 };
	});

	// The join link of a parallel step is not drawn: its branches already end at the join step, and a
	// second line across the branches would only cross them. The node shows the join in its summary.
	const edges = steps.flatMap((s) =>
		targets(s).filter(({ kind }) => kind !== 'join').map(({ kind, to }) => {
			const from = pos.get(s.id)!;
			const target = to ? pos.get(to) : undefined;
			const x1 = from.x + NODE_W / 2;
			const y1 = from.y + NODE_H;
			// A link to an unknown step points at a stub below its step, drawn in red.
			const x2 = target ? target.x + NODE_W / 2 : x1;
			const y2 = target ? target.y : y1 + GAP_Y / 2;
			const bend = Math.max(24, Math.abs(y2 - y1) / 2);
			let path = y2 > y1 ? `M${x1},${y1} C${x1},${y1 + bend} ${x2},${y2 - bend} ${x2},${y2}` : `M${x1},${y1} C${x1 + 60},${y1 + 60} ${x2 + 60},${y2 - 60} ${x2},${y2}`;
			// A link that skips rows runs in a lane beside the rows it skips, so it never passes under a step.
			const fromRow = depth.get(s.id)!;
			const toRow = to && target ? depth.get(to)! : fromRow;
			if (toRow - fromRow > 1) {
				const between = nodes.filter((n) => depth.get(n.step.id)! > fromRow && depth.get(n.step.id)! < toRow);
				const right = x1 >= width / 2;
				const lane = right ? Math.max(...between.map((n) => n.x + NODE_W)) + 14 : Math.min(...between.map((n) => n.x)) - 14;
				const top = y1 + GAP_Y / 2;
				const bottom = y2 - GAP_Y / 2;
				path = `M${x1},${y1} C${x1},${top} ${lane},${y1} ${lane},${top} L${lane},${bottom} C${lane},${y2} ${x2},${bottom} ${x2},${y2}`;
			}
			return { kind, path, broken: !target, labelX: (x1 + x2) / 2 + (x1 === x2 ? 22 : 0), labelY: y1 + Math.min(22, (y2 - y1) / 2 + 4) };
		})
	);
	return { nodes, edges, width, height, nodeWidth: NODE_W, nodeHeight: NODE_H };
}

export type Problem = { step: string; key: 'unknownTarget' | 'missingTarget' | 'unreachable' | 'noEnd' | 'noHumanTask'; target?: string };

/** Problems the designer can show while editing. The node's validation covers the rest on save. */
export function localProblems(steps: Step[]): Problem[] {
	const ids = new Set(steps.map((s) => s.id));
	const problems: Problem[] = [];
	for (const s of steps) {
		for (const { to } of targets(s)) {
			if (!to) problems.push({ step: s.id, key: 'missingTarget' });
			else if (!ids.has(to)) problems.push({ step: s.id, key: 'unknownTarget', target: to });
		}
	}
	if (steps.length) {
		const seen = new Set<string>([steps[0].id]);
		const queue = [steps[0]];
		while (queue.length) {
			for (const { to } of targets(queue.shift()!)) {
				const next = steps.find((x) => x.id === to);
				if (next && !seen.has(next.id)) {
					seen.add(next.id);
					queue.push(next);
				}
			}
		}
		steps.filter((s) => !seen.has(s.id)).forEach((s) => problems.push({ step: s.id, key: 'unreachable' }));
		if (!steps.some((s) => s.type === 'end')) problems.push({ step: '*', key: 'noEnd' });
		if (!steps.some((s) => s.type === 'humanTask')) problems.push({ step: '*', key: 'noHumanTask' });
	}
	return problems;
}

const LINK_KEYS = ['next', 'then', 'else', 'onTimeout', 'join'] as const;

function defaults(type: StepType): Partial<Step> {
	switch (type) {
		case 'activity':
			return { activity: 'screening' };
		case 'externalCheck':
			return { check: 'screening' };
		case 'branch':
			return { when: 'allSatisfied' };
		case 'humanTask':
			return { role: 'officer' };
		case 'timer':
			return { minutes: 60 };
		case 'waitForEvent':
			return { event: 'documentsReceived' };
		case 'parallel':
			return { branches: [] };
		case 'http':
			return { http: { connection: '', method: 'POST', path: '/', body: [], outputs: [] } };
		case 'notification':
			return { notification: { message: '' } };
		default:
			return {};
	}
}

/** Adds a step. After a selected single-link step, the new step goes between it and its next step. */
export function addStep(steps: Step[], type: StepType, afterId: string | null): { steps: Step[]; id: string } {
	let n = steps.length + 1;
	while (steps.some((s) => s.id === `${type}${n}`)) n++;
	const id = `${type}${n}`;
	const step: Step = { id, type, ...defaults(type) };
	const after = steps.find((s) => s.id === afterId);
	if (after && after.type !== 'end' && after.type !== 'branch' && after.type !== 'parallel') {
		if (type !== 'end') step.next = after.next;
		if (type === 'branch') {
			step.then = after.next;
			step.else = after.next;
			delete step.next;
		}
		after.next = id;
		const index = steps.indexOf(after);
		return { steps: [...steps.slice(0, index + 1), step, ...steps.slice(index + 1)], id };
	}
	const endIndex = steps.findIndex((s) => s.type === 'end');
	return { steps: endIndex < 0 ? [...steps, step] : [...steps.slice(0, endIndex), step, ...steps.slice(endIndex)], id };
}

/**
 * ADR-093: the steps of an application or of a trip clearance. A definition holds both: the trip's steps are those behind its
 * entry step. A step that nothing leads to yet is shown with the application.
 */
export function stepsOf(steps: Step[], tripEntry: string | null, part: 'application' | 'trip'): Step[] {
	const reach = (from: string | null | undefined) => {
		const seen = new Set<string>();
		const open = from ? [from] : [];
		for (let id = open.pop(); id; id = open.pop()) {
			const step = seen.has(id) ? undefined : steps.find((s) => s.id === id);
			if (!step) continue;
			seen.add(id);
			open.push(...targets(step).flatMap((l) => (l.to ? [l.to] : [])));
		}
		return seen;
	};
	const trip = reach(tripEntry);
	if (part === 'trip') return steps.filter((s) => trip.has(s.id)).sort((a, b) => Number(b.id === tripEntry) - Number(a.id === tripEntry));
	const own = reach(steps[0]?.id);
	return steps.filter((s) => own.has(s.id) || !trip.has(s.id));
}

/** Removes a step; links to it move to its next step where it has exactly one. */
export function removeStep(steps: Step[], id: string): Step[] {
	const gone = steps.find((s) => s.id === id);
	const onward = gone && gone.type !== 'branch' && gone.type !== 'parallel' ? gone.next : undefined;
	return steps
		.filter((s) => s.id !== id)
		.map((s) => {
			for (const key of LINK_KEYS) if (s[key] === id) s[key] = onward;
			if (s.branches) s.branches = s.branches.filter((b) => b !== id);
			if (s.cases) s.cases = s.cases.map((c) => (c.next === id ? { ...c, next: onward ?? '' } : c));
			return s;
		});
}

export function renameStep(steps: Step[], from: string, to: string): Step[] {
	return steps.map((s) => {
		if (s.id === from) s.id = to;
		for (const key of LINK_KEYS) if (s[key] === from) s[key] = to;
		if (s.branches) s.branches = s.branches.map((b) => (b === from ? to : b));
		if (s.cases) s.cases = s.cases.map((c) => (c.next === from ? { ...c, next: to } : c));
		return s;
	});
}

/** Changes a step's type: keeps its id and onward link, drops fields the new type does not use. */
export function retype(steps: Step[], id: string, type: StepType): Step[] {
	return steps.map((s) => {
		if (s.id !== id) return s;
		const onward = s.next ?? s.then ?? s.join;
		const step: Step = { id, type, ...defaults(type) };
		if (type === 'branch') {
			step.then = onward;
			step.else = onward;
		} else if (type === 'parallel') step.join = onward;
		else if (type !== 'end') step.next = onward;
		return step;
	});
}

/** Moves a step up or down the list; the first step is where the workflow starts. */
export function moveStep(steps: Step[], id: string, by: -1 | 1): Step[] {
	const index = steps.findIndex((s) => s.id === id);
	const to = index + by;
	if (index < 0 || to < 0 || to >= steps.length) return steps;
	const copy = [...steps];
	[copy[index], copy[to]] = [copy[to], copy[index]];
	return copy;
}

/** Inserts a new step on the link from one step to another (the "+" on an edge). */
export function insertOnLink(steps: Step[], fromId: string, kind: EdgeKind, index: number, type: StepType): { steps: Step[]; id: string } {
	let n = steps.length + 1;
	while (steps.some((s) => s.id === `${type}${n}`)) n++;
	const id = `${type}${n}`;
	const from = steps.find((s) => s.id === fromId);
	if (!from) return { steps, id };
	const target = targets(from).filter((t) => t.kind === kind)[kind === 'case' || kind === 'branch' ? index : 0]?.to;
	const step: Step = { id, type, ...defaults(type) };
	if (type === 'branch') {
		step.cases = [];
		step.else = target;
	} else if (type === 'parallel') step.join = target;
	else if (type !== 'end') step.next = target;
	const copy = steps.map((s) => ({ ...s }));
	const source = copy.find((s) => s.id === fromId)!;
	if (kind === 'case' && source.cases) source.cases = source.cases.map((c, i) => (i === index ? { ...c, next: id } : c));
	else if (kind === 'branch' && source.branches) source.branches = source.branches.map((b, i) => (i === index ? id : b));
	else if (kind === 'then') source.then = id;
	else if (kind === 'else') source.else = id;
	else if (kind === 'timeout') source.onTimeout = id;
	else source.next = id;
	const at = copy.indexOf(source);
	return { steps: [...copy.slice(0, at + 1), step, ...copy.slice(at + 1)], id };
}

/** The step types an author may add here: a block definition may not hold officer tasks, grants or other blocks. */
export function addableTypes(mode: 'product' | 'block'): StepType[] {
	const hidden = new Set<string>(['externalCheck', ...(mode === 'block' ? ['humanTask', 'autoGrant', 'block'] : [])]);
	return STEP_TYPES.filter((t) => !hidden.has(t));
}

/**
 * OP item 30: the expected path of a workflow (AMAN's default flow): from the first step, follow the default way out
 * of each step (a condition's default path, an automatic grant's next step, a parallel step's join) until the end.
 */
export function defaultPath(steps: Step[]): Step[] {
	const byId = new Map(steps.map((s) => [s.id, s]));
	const path: Step[] = [];
	const seen = new Set<string>();
	let current: Step | undefined = steps[0];
	while (current && !seen.has(current.id) && path.length < 60) {
		seen.add(current.id);
		path.push(current);
		const next: string | undefined =
			current.type === 'branch' ? (current.cases?.length ? current.else : (current.then ?? current.else))
			: current.type === 'parallel' ? current.join
			: current.type === 'end' ? undefined
			: current.next;
		current = next ? byId.get(next) : undefined;
	}
	return path;
}
