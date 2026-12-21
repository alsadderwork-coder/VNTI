import type { Component } from 'svelte';
import type { HttpStepConfig } from '../workflow.js';
import {
	Zap, Scale, GitBranch, UserCheck, BadgeCheck, Timer, Hourglass, Split, Globe, BellRing, Boxes, CircleStop,
	FileText, ClipboardList, ShieldCheck, Search, Mail, Database, CircleCheck, ShieldAlert, Cpu, Fingerprint, Wallet, CreditCard, ScanFace, IdCard, Gauge, Landmark
} from '@lucide/svelte';

/** Text in both portal languages, as the node's catalogue sends it. */
export type Localised = { en: string; ar: string };

/** GET /workflow/catalogue (WorkflowCatalogue.cs): what the designer may offer. */
export type StepTypeDescriptor = {
	code: string;
	category: string;
	icon: string;
	tone: string;
	name: Localised;
	description: Localised;
	waits: boolean;
	inParallel: boolean;
	fields: string[];
};
export type ActivityDescriptor = { code: string; icon: string; name: Localised; description: Localised; results: string[]; waits: boolean; inParallel: boolean };
export type FactDescriptor = { field: string; type: 'boolean' | 'number' | 'text' | 'choice'; source: string; name: Localised; values?: string[] | null };
export type Catalogue = {
	stepTypes: StepTypeDescriptor[];
	activities: ActivityDescriptor[];
	facts: FactDescriptor[];
	operators: Record<string, string[]>;
	outcomes: string[];
	httpMethods: string[];
	sendableFacts: string[];
	/** ADR-071: personal data an HTTP step may send to a connection approved for it. */
	personalFacts?: FactDescriptor[] | null;
	/** OP item 28: the country's published catalogue activities (HTTP, Notification, Document, Additional information). */
	countryActivities?: CatalogueEntry[] | null;
	/** ADR-069: the country's published risk matrices a riskAssessment step may name. */
	riskMatrices?: { code: string; version: number; name: Record<string, string>; description?: string | null; criteria: number; size: number }[] | null;
};

/** OP item 28: one entry of the activity catalogue. */
export type CatalogueEntry = {
	code: string;
	version: number;
	category: 'operational' | 'http' | 'notification' | 'document' | 'additionalInformation';
	name: Localised;
	description?: Localised | null;
	icon?: string | null;
	colour?: string | null;
	appliesTo: string[];
	autoProcess: boolean;
	builtIn: boolean;
	waits: boolean;
};

export type ActivityBody = {
	category: CatalogueEntry['category'];
	name: Localised;
	description?: Localised | null;
	icon?: string | null;
	colour?: string | null;
	appliesTo: string[];
	autoProcess: boolean;
	http?: HttpStepConfig | null;
	notification?: { message: string; recipients?: string | null; officerRole?: string | null } | null;
	request?: { question: string; respondWithinDays: number; documents?: { name: string; required: boolean }[] | null; formCode?: string | null } | null;
};

export type ActivityVersion = {
	id: string;
	code: string;
	versionNumber: number;
	category: CatalogueEntry['category'];
	status: 'Draft' | 'AwaitingApproval' | 'Published' | 'Retired';
	body: ActivityBody;
	changeNote: string | null;
	createdBy: string;
	createdAt: string;
	submittedBy: string | null;
	publishedBy: string | null;
	publishedAt: string | null;
};

export type ActivityCatalogue = { builtIn: CatalogueEntry[]; country: ActivityVersion[]; published: CatalogueEntry[] };

/** GET /workflow/connections: never the secret, only whether one is configured. */
export type Connection = { name: string; host: string; description?: string | null; secretConfigured: boolean; allowed: boolean; problem?: string | null; personalData?: boolean };

export type Issue = { code: string; stepId?: string | null; message: string };
export type Validation = { issues: Issue[]; productProblems: string[] };

export type BlockView = {
	id: string;
	code: string;
	versionNumber: number;
	name: string;
	description?: string | null;
	status: 'Draft' | 'AwaitingApproval' | 'Published' | 'Retired';
	steps: import('#lib/workflow.js').Step[];
	changeNote?: string | null;
	createdBy: string;
	createdAt: string;
	submittedBy?: string | null;
	submittedAt?: string | null;
	publishedBy?: string | null;
	publishedAt?: string | null;
};

export type DryRunStep = { order: number; stepId: string; type: string; outcome: string; detail?: string | null };
export type DryRunResult = { status: string; steps: DryRunStep[]; findings: { ruleId: string; dimension: string; outcome: string; explanation: string }[]; facts: Record<string, string | null> };

export const icons: Record<string, Component<{ class?: string }>> = {
	activity: Zap,
	policy: Scale,
	branch: GitBranch,
	human: UserCheck,
	grant: BadgeCheck,
	timer: Timer,
	wait: Hourglass,
	parallel: Split,
	http: Globe,
	notification: BellRing,
	block: Boxes,
	end: CircleStop
};

/** OP item 28: icons of catalogue activities (built-in and the country's own). */
export const activityIcons: Record<string, Component<{ class?: string }>> = {
	activity: Zap,
	globe: Globe,
	bell: BellRing,
	file: FileText,
	form: ClipboardList,
	shield: ShieldCheck,
	search: Search,
	mail: Mail,
	database: Database,
	check: CircleCheck,
	screening: ShieldAlert,
	document: FileText,
	chip: Cpu,
	identity: Fingerprint,
	finance: Wallet,
	payment: CreditCard,
	face: ScanFace,
	card: IdCard,
	risk: Gauge,
	issuer: Landmark
};


/** Accent of a step card by the catalogue's tone: the icon bubble and the selection ring. */
export const tones: Record<string, { bubble: string; ring: string }> = {
	primary: { bubble: 'bg-primary/12 text-primary', ring: 'ring-primary/60' },
	info: { bubble: 'bg-sky-500/12 text-sky-600 dark:text-sky-400', ring: 'ring-sky-500/60' },
	warning: { bubble: 'bg-amber-500/15 text-amber-600 dark:text-amber-400', ring: 'ring-amber-500/60' },
	success: { bubble: 'bg-emerald-500/12 text-emerald-600 dark:text-emerald-400', ring: 'ring-emerald-500/60' },
	muted: { bubble: 'bg-muted text-muted-foreground', ring: 'ring-ring/60' }
};
