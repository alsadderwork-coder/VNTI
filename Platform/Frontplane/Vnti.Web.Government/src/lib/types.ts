import type { LocalText } from '@vnti/ui/content-languages';

export interface CaseSummary {
	id: string;
	applicationNumber: string;
	applicantName: string;
	nationality: string;
	productCode: string;
	productVersion: number;
	expedited: boolean;
	status: string;
	receivedAt: string;
	openTaskId: string | null;
	claimedBy: string | null;
	decisionDueAt?: string | null;
	/** ADR-098: when the last quarter of the time begins, and since when the clock stands still for the traveller's answer. */
	decisionWarnAt?: string | null;
	decisionPausedAt?: string | null;
	/** ADR-028: the traveller asked for this destination first among their own applications. */
	priority?: boolean;
	/** The step of the open task, for example employer-change (ADR-028). */
	openTaskStep?: string | null;
	/** ADR-049: this country's risk level of the case. */
	riskLevel?: 'low' | 'medium' | 'high' | 'critical' | null;
	/** OP item 8: who holds the claim, by name (email on hover). */
	claimant?: StaffRef | null;
	/** ADR-092: when the traveller answered; until a decision or a new question the case shows as Resubmitted. */
	resubmittedAt?: string | null;
	/** ADR-094: the state of the approval, and the action a supervisor has to agree to. */
	approvalStatus?: string | null;
	pendingAction?: ApprovalAction | null;
	/** ADR-095: own citizen or foreign applicant; a citizen of a non-member this country approves first. */
	kind?: 'citizens' | 'foreign' | null;
	firstApprover?: boolean;
	/** ADR-097: a renewal of an earlier approval here; null when the list does not know (applications from before). */
	renewal?: boolean | null;
}

/** ADR-092: who works on the case. free: this person may claim it; releasedAt: when the claim ends without activity. */
export interface CaseClaim {
	state: 'mine' | 'other' | 'free' | 'read-only';
	holder?: StaffRef | null;
	releasedAt?: string | null;
	/** For the holder: the last activity the page knows of, sent back when the page is left. */
	activeAt?: string | null;
}

export type ApprovalAction = 'suspend' | 'reinstate' | 'revoke';

/** ADR-094: what this person may do with the approval now, by its status and Country settings. */
export interface ApprovalActions {
	actions: { action: ApprovalAction; rule: 'at-once' | 'needs-approval' }[];
	pending?: { action: ApprovalAction; requestedBy: StaffRef; requestedAt: string; reasonCode: string; note: string | null; suspendedUntil?: string | null } | null;
	canApprove: boolean;
	canDecline: boolean;
	canWithdraw: boolean;
}

/** OP item 8: a staff member as shown in lists and records, never by account id. */
export interface StaffRef {
	id: string;
	name: string;
	email?: string | null;
}

export interface CaseDetail {
	summary: CaseSummary;
	retention?: { legalHold: boolean; legalHoldReason: string | null; contentRedactedAt: string | null } | null;
	package: {
		subjectId: string;
		productCode: string;
		productVersion: number;
		expedited: boolean;
		applicant: {
			givenNames: string;
			surname: string;
			dateOfBirth: string;
			nationality: string;
			names?: { script: string; purpose: string; givenNames: string; surname: string; transliterationScheme: string | null }[] | null;
			vettingBasis?: string | null;
			/** ADR-061: internal verification level, in-person confirmations, and the residence for the residency country. */
			verification?: 'verified' | 'partiallyVerified' | null;
			confirmations?: { country: string; confirmedAt: string }[] | null;
			residence?: { country: string; validUntil: string } | null;
		};
		document: { documentType: string; issuingCountry: string; number: string; expiresOn: string; chipStatus: string };
		/** ADR-063 (walkthrough item 12): document types withheld by the traveller's hosting country. */
		withheldAttachments?: string[] | null;
		supportingDocuments?: { documentType: string; issuingCountry: string; number: string; expiresOn: string }[] | null;
		evidence: { kind: string; outcome: string; confidence: number | null; provider: string; observedAt: string; modality?: string | null; method?: string | null; quality?: number | null; processingLocation?: string | null; assuranceLevel?: number | null }[];
		answers: Record<string, string>;
		disclosedFields: string[];
		financial?: FinancialAssertions | null;
		priority?: boolean;
		employer?: Employer | null;
		/** ADR-051: address and phone, when the service asks for them. */
		contact?: { addressLine1: string; addressLine2: string | null; city: string; region: string | null; postalCode: string | null; country: string; phone: string; cityCode?: string | null; cityNotListed?: boolean } | null;
		/** OP item 25: the country that approved the application first, where the service uses it. */
		firstApprovedBy?: { country: string; kind: 'home' | 'primary'; approvedAt: string } | null;
		renewsApplicationNumber?: string | null;
		/** ADR-095: what the home country says about its citizen: its risk level and a note, or why there is none. */
		homeAssessment?: { country: string; state: 'given' | 'not-shared' | 'not-assessed'; level?: string | null; note?: string | null } | null;
	} | null;
	findings: { round: number; dimension: string; ruleId: string; outcome: string; explanation: string; evidenceRef: string | null; kind?: string | null; subject?: string | null }[];
	checks: { checkKind: string; status: string; resultCode: string; provider: string; reference: string | null; completedAt: string; detail: string | null }[];
	screeningHits: ScreeningHit[];
	/** ADR-085: the steps of the case's open tasks, and whether this person can claim the case now. */
	openTaskSteps?: string[] | null;
	claimable?: boolean;
	events: { from: string | null; to: string; actor: string; reason: string | null; occurredAt: string }[];
	workflowLog: { stepId: string; stepType: string; outcome: string; detail: string | null; occurredAt: string }[];
	informationRequests: { id: string; question: string; status: string; requestedAt: string; respondBy: string; response: string | null; respondedAt: string | null; documents?: { name: string; required: boolean }[] | null; formName?: string | null; answers?: { field: string; label: string; value: string }[] | null }[];
	decision: { stage: string; outcome: string; automated: boolean; decidedBy: string; reasonCode: string; reasonText: string | null; productVersionNumber: number; decidedAt: string; travellerNote?: string | null; noteForCountries?: string | null } | null;
	payment: { amount: number; currency: string; status: string; completedAt: string | null } | null;
	authorisation: AuthorisationView | null;
	/** OP item 8: staff on the page by account id. */
	staff?: Record<string, StaffRef> | null;
	waits?: { stepId: string; kind: 'Timer' | 'Event'; eventName: string | null; dueAt: string | null; createdAt: string }[] | null;
	/** Officer outcomes the workflow's review step allows now (ADR-038); null = every outcome. */
	allowedOutcomes?: string[] | null;
	taskDueAt?: string | null;
	/** ADR-040: documents the traveller uploaded; opening one is audited. */
	attachments?: { id: string; requirementCode: string; label: string | null; fileName: string; mediaType: string; sizeBytes: number; sha256: string; receivedAt: string; available: boolean }[] | null;
	/** ADR-076: face photos, opened like an attachment; a trip's selfie names its check. */
	photos?: { id: string; kind: 'passport' | 'live' | 'trip'; tripCheckId: string | null; takenAt: string }[] | null;
	/** ADR-049: this country's risk rules; never sent to another country. */
	risk?: { level: 'low' | 'medium' | 'high' | 'critical'; likelihood: number; severity: number; matched: { id: string; name: string; axis: string; score: number; explanation: string }[]; assessedAt: string; matrix?: string | null; grid?: RiskGrid | null } | null;
	/** ADR-049: the case's part in a submission to several countries. */
	submission?: { stage: 'firstApproval' | 'destination'; firstApprovalKind: 'home' | 'primary' | null; waitingDestinations: { country: string; productCode: string }[]; collectedForOthers: number | null; paidTo: string | null } | null;
	/** ADR-059: the answers with the label they were asked with; form names the applicant form a field came from. */
	answers?: { id: string; label: string; value: string; form: string | null }[] | null;
	/** ADR-063: the country's decision reasons (outcome grant or refuse) and whether a note to the traveller is allowed. */
	decisionReasons?: DecisionReason[] | null;
	travellerNoteAllowed?: boolean;
	/** ADR-089: this country lets the traveller read the reason of a refusal. */
	refusalReasonShown?: boolean;
	/** ADR-063 (walkthrough item 5): this country's own earlier decisions on the person, by document or identity. */
	previousDecisions?: PreviousDecision[] | null;
	/** ADR-090: every status change of the authorisation, and the employers the traveller replaced after applying. */
	authorisationHistory?: { status: string; actor: string; reason: string | null; occurredAt: string }[] | null;
	previousEmployers?: { employer: Employer; replacedAt: string }[] | null;
	workflowRunId?: string | null;
	claim?: CaseClaim | null;
	approvalActions?: ApprovalActions | null;
	/** ADR-092: the reason Grant opens with; null when something in the case speaks against "all requirements are met". */
	preselectedGrantReason?: string | null;
	/** ADR-095: this decision goes with this country's risk level to the other countries, with an optional note. */
	tellsOtherCountries?: boolean;
	/** ADR-097: the approval of this country a renewal follows. */
	earlierApproval?: { applicationId: string; applicationNumber: string; authorisationNumber: string; status: string; grantedAt: string; validUntil: string } | null;
}

export interface Employer {
	organisation: string;
	role: string;
	country: string;
	registrationNumber: string | null;
	status?: string | null;
}

/** ADR-090: the matrix as it was at the assessment; cells row by row, likelihood 1 first, severity 1 to size within a row. */
export interface RiskGrid {
	size: number;
	cells: ('low' | 'medium' | 'high' | 'critical')[];
	likelihoodLabels?: string[] | null;
	severityLabels?: string[] | null;
}

/** ADR-090: what this country's own feeds recorded on the case, one journey for each trip; checkId null: a journey nobody declared. */
export interface CaseTravel {
	journeys: { checkId: string | null; arrivalDate: string; records: TravelRecord[] }[];
	entriesUsed: number;
	maxEntries: number | null;
}

export interface TravelRecord {
	kind: 'booked' | 'checkedIn' | 'boarded' | 'departed' | 'arrived' | 'noShow' | 'cancelled' | 'entered' | 'left';
	at: string;
	day: string;
	place: string | null;
	flight: string | null;
	reference: string | null;
	until: string | null;
}

export interface AuthorisationView {
	id: string;
	authorisationNumber: string;
	applicationId: string;
	applicationNumber: string;
	productCode: string;
	status: string;
	validFrom: string;
	validUntil: string;
	issuedAt: string;
	fastTrack?: boolean;
	border?: { state: 'Pending' | 'Synced' | 'Failing'; revision: number; syncedRevision: number | null; syncedAt: string | null; attempts: number; nextAttemptAt: string | null; error: string | null } | null;
	/** OP item 24: the traveller's name and passport number. */
	travellerName?: string | null;
	passportNumber?: string | null;
	/** OP items 22 and 23: reason code and staff note of the latest change, and when a suspension ends by itself. */
	statusReasonCode?: string | null;
	statusNote?: string | null;
	suspendedUntil?: string | null;
	pending?: ApprovalActions['pending'];
}

/** OP item 22: a reason from the country lookup and the actions it is offered for. */
export interface AuthorisationStatusReason {
	code: string;
	actions: ('suspend' | 'revoke' | 'reinstate')[];
	label: Record<string, string>;
}

export interface ProductVersionView {
	id: string;
	productCode: string;
	versionNumber: number;
	name: string;
	status: string;
	definitionJson: string;
	createdAt: string;
	submittedBy: string | null;
	submittedAt: string | null;
	publishedAt: string | null;
	publishedBy: string | null;
	/** ADR-038: what the submitter said changed, and the definition as designed (with block steps). */
	changeNote?: string | null;
	designJson?: string | null;
	createdBy?: string | null;
}

export interface VerifierView {
	id: string;
	clientId: string;
	name: string;
	claimSet: string;
	active: boolean;
	createdAt: string;
}

export interface CountRow {
	key: string;
	count: number;
}

export interface TargetRow {
	tier: string;
	decided: number;
	withinTarget: number;
	openOverdue: number;
}

/** An integration adapter declaration (FR-INT-003). */
export interface AdapterDeclaration {
	id: string;
	name: string;
	categories: string[];
	direction: string;
	operations: string[];
	dataCategories: string[];
	availability: string[];
	authentication: string;
	timeoutSeconds: number;
	retryPolicy: string;
	retention: string;
	processingLocations: string[];
	storageLocations: string[];
}

/** FR-INT-007: outcome of recorded calls to one outbound adapter. */
export interface AdapterHealth {
	adapterId: string;
	state: 'Unknown' | 'Up' | 'Degraded' | 'Down';
	succeeded24h: number;
	failed24h: number;
	availabilityPercent24h: number | null;
	consecutiveFailures: number;
	lastSuccessAt: string | null;
	lastFailureAt: string | null;
	lastError: string | null;
}

export interface NodeReport {
	targets?: TargetRow[] | null;
	from: string;
	to: string;
	generatedAt: string;
	applicationsReceived: number;
	applicationsByStatus: CountRow[];
	applicationsByProduct: CountRow[];
	decisions: CountRow[];
	processingTime: { decided: number; averageHours: number | null; medianHours: number | null; p90Hours: number | null };
	queue: { openTasks: number; unclaimed: number; oldestOpenSince: string | null; oldestAgeHours: number | null };
	pendingExternalChecks: number;
	payments: CountRow[];
	credentials: CountRow[];
	integrations: { checkKind: string; completed: number; unavailable: number; lastUnavailableAt: string | null }[];
	messaging: { pending: number; retrying: number; parked: number; oldestPendingSince: string | null };
}

export const crossBorderScopes = [
	{ value: 'application-history', label: 'Application history' },
	{ value: 'decision-history', label: 'Decision history' },
	{ value: 'authorisation-status', label: 'Authorisation status' }
] as const;

export interface ReleasedData {
	applications: { applicationNumber: string; productCode: string; status: string; receivedAt: string; decidedAt: string | null }[] | null;
	decisions: { applicationNumber: string; outcome: string; reasonCode: string; stage: string; decidedAt: string }[] | null;
	authorisations: { authorisationNumber: string; productCode: string; status: string; validFrom: string; validUntil: string }[] | null;
}

export interface CrossBorderView {
	id: string;
	requestId: string;
	direction: 'Outgoing' | 'Incoming';
	counterpartCountry: string;
	applicationNumber: string;
	purpose: string;
	legalBasis: string;
	scope: string[];
	requestedBy: string;
	requestedAt: string;
	status: 'Pending' | 'Released' | 'Refused' | 'Undeliverable' | 'InvalidResponse' | 'NoRecord' | 'ClarificationRequested' | 'Withdrawn';
	releasedScope: string[];
	decidedBy: string | null;
	decisionNote: string | null;
	decidedAt: string | null;
	data: ReleasedData | null;
	availableRecords: Record<string, number> | null;
	/** OP items 18, 19: the provider's response target, whether it has passed, and the free text both ways. */
	dueAt?: string | null;
	overdue?: boolean;
	extraRequested?: string | null;
	extraShared?: string | null;
	/** O38: the clarification exchange between provider and requester. */
	clarifications?: { from: 'provider' | 'requester'; text: string; by?: string | null; at: string }[] | null;
}

/** What the New request form offers (OP item 13). */
export interface CountryRequestOptions { members: string[]; legalBases: { code: string; label: Record<string, string> }[]; scopes: string[]; responseDays: number }

export const scopeLabel = (value: string) => crossBorderScopes.find((s) => s.value === value)?.label ?? value;

export interface ScreeningHit {
	id: string;
	/** ADR-063 (walkthrough item 11): the name that matched: "passport", or "purpose:script" such as "native:Arab". */
	matchedName?: string | null;
	source: string;
	sourceKind: 'Official' | 'Commercial';
	listVersion: string;
	matchType: string;
	confidence: number;
	matchAttributes: string;
	observedAt: string;
	status: 'Unresolved' | 'Confirmed' | 'FalsePositive' | 'Stale';
	resolvedBy: string | null;
	resolution: string | null;
	resolvedAt: string | null;
}

/** Financial assertions derived by VNTI; groups the product is not authorised to receive are null (FR-FIN-015). */
export interface FinancialAssertions {
	documentClass: string | null;
	method: string | null;
	sourceVerified: boolean | null;
	currency: string | null;
	periodStart: string | null;
	periodEnd: string | null;
	openingBalance: number | null;
	closingBalance: number | null;
	averageBalance: number | null;
	minimumBalance: number | null;
	recurringIncome: boolean | null;
	monthlyIncome: number | null;
	minFieldConfidence: number | null;
	issues: string[] | null;
	analysedAt: string;
}


export type StaffAccount = {
	id: string;
	email: string;
	displayName: string;
	role: string;
	active: boolean;
	invitationPending: boolean;
	locked: boolean;
	createdAt: string;
};

export interface SimulationFinding {
	dimension: string;
	ruleId: string;
	outcome: string;
	explanation: string;
}

export interface SimulationResult {
	caseId: string;
	description: string;
	route: 'AutoGrantEligible' | 'OfficerReview';
	findings: SimulationFinding[];
	currentRoute: string | null;
	currentFindings: SimulationFinding[] | null;
	changed: boolean;
}

/** FR-POL-010: synthetic cases evaluated against a version and the published one. */
export interface PolicySimulation {
	versionId: string;
	productCode: string;
	versionNumber: number;
	comparedWithVersion: number | null;
	results: SimulationResult[];
}

export interface NotificationTemplateView {
	id: string;
	eventKey: string;
	language: string;
	channel: string;
	templateVersion: number;
	subject: string;
	body: string;
	createdBy: string;
	createdAt: string;
}

export interface NotificationTemplateCatalogue {
	events: string[];
	languages: string[];
	channels: string[];
	placeholders: string[];
	current: NotificationTemplateView[];
}

export interface CarrierPolicySettings {
	fallbacks: string[];
	minimumAvailabilityPercent: number;
	current: { version: number; availabilityTargetPercent: number; fallback: string; instructions: string; contact: string; createdBy: string; createdAt: string } | null;
}

/** FR-PAY-008, 009: fee ledger for a period, by recipient and account code, with provider reconciliation. */
export interface SettlementReport {
	country: string;
	from: string;
	to: string;
	generatedAt: string;
	lines: { recipient: string; lineCode: string; accountCode: string | null; currency: string; collected: number; chargedBack: number; net: number; tax: number; exemptions: number; exemptedAmount: number }[];
	totals: { recipient: string; currency: string; collected: number; chargedBack: number; net: number; tax: number }[];
	reconciliation: {
		providerAvailable: boolean;
		orders: number;
		matched: number;
		issues: { orderId: string; checkoutId: string | null; issue: string; vntiAmount: number | null; providerAmount: number | null; vntiStatus: string | null; providerStatus: string | null }[];
	};
}

export interface AdapterSettingChange {
	id: string;
	adapterId: string;
	enabled: boolean;
	timeoutSeconds: number;
	reason: string;
	proposedBy: string;
	proposedAt: string;
	status: 'Proposed' | 'Applied' | 'Rejected' | 'Superseded';
	decidedBy: string | null;
	decidedAt: string | null;
	decisionNote: string | null;
}

/** FR-ADM-001: an adapter, the settings in force and a change awaiting a second administrator. */
export interface AdapterSettings {
	declaration: AdapterDeclaration;
	enabled: boolean;
	timeoutSeconds: number;
	overridden: boolean;
	pending: AdapterSettingChange | null;
	history: AdapterSettingChange[];
}

/** ADR-033 R3: the node's legal-basis register (instrument citations, never legal advice). */
export interface LegalBasisView {
	enrolment: string | null;
	retention: string | null;
	crossBorderTransfer: string | null;
	exchange: Record<string, string>;
	members: string[];
	goLiveProblems: string[];
}

/** ADR-041: one pre-travel check of a trip the traveller declared. */
/** A document the officer can ask the traveller for: from the lookup information-documents, or an additional one. */
export interface RequestableDocument {
	code: string;
	label: LocalText;
}

export interface TripCheckView {
	id: string;
	mode: 'air' | 'sea' | 'land';
	carrier: string | null;
	serviceNumber: string | null;
	arrivalDate: string;
	status: 'Queued' | 'Running' | 'AwaitingOfficer' | 'Clear' | 'ActionNeeded' | 'Cancelled';
	reasons: string[];
	requestedAt: string;
	completedAt: string | null;
	/** ADR-063: what the traveller declared when asking for trip clearance. */
	departureDate: string | null;
	purpose: string | null;
	stayDays: number | null;
	identityRechecked: boolean;
	decidedBy: string | null;
	/** ADR-093: the officer's reason, when the traveller confirmed the passport, and the national system's answer about fines. */
	decisionNote?: string | null;
	passportConfirmedAt?: string | null;
	fines?: { result: 'none' | 'unpaid' | 'not-checked'; amount: number | null; currency: string | null; reference: string | null; checkedAt: string | null } | null;
}

/** ADR-093: one trip on its own page. */
export interface TripPage {
	trip: TripCheckView;
	state: string;
	applicationId: string;
	applicationNumber: string;
	traveller: { fullName: string; nationality: string; dateOfBirth: string; passportNumber: string; issuingCountry: string; passportExpiresOn: string | null } | null;
	photos: { id: string; kind: 'trip' | 'passport' | 'live' }[];
	riskLevel: string | null;
	approval: { id: string; number: string; status: string; issuedAt: string; validFrom: string; validUntil: string; suspendedUntil: string | null; statusReasonCode: string | null } | null;
	approvalActions: ApprovalActions | null;
	entryRights: { typeCode: string; status: string; entriesAllowed: number | null; entriesUsed: number; validUntil: string | null; evisaReference: string | null }[];
	entriesUsed: number;
	maxEntries: number | null;
	maxStayDays: number;
	recordProblems: string[];
	checks: { checkKind: string; result: string | null; completed: boolean; completedAt: string; before: string | null }[];
	travel: TravelRecord[];
	earlier: { checkId: string | null; arrivalDate: string; carrier: string | null; serviceNumber: string | null; state: string | null; decidedBy: StaffRef | null; decisionNote: string | null; travel: TravelRecord[] }[];
	claim: CaseClaim;
	decidedBy: StaffRef | null;
	purpose: LocalText | null;
}

/** ADR-045: a product or block with its versions, as AMAN's grouped workflow list. */
export interface WorkflowLibraryEntry {
	kind: 'product' | 'block';
	code: string;
	name: string;
	active: boolean;
	archived: boolean;
	classifications: string[];
	latestVersion: number;
	publishedVersion: number | null;
	latestStatus: string;
	updatedAt: string;
}

export interface PackagePreviewItem {
	kind: 'product' | 'block';
	code: string;
	sourceVersion: number;
	name: string;
	status: 'New' | 'Identical' | 'Conflict' | 'MissingDependency';
	localLatestVersion: number | null;
	details: string[];
	defaultResolution: 'skip' | 'import' | 'rename';
}

export interface PackagePreview {
	source: string;
	exportedAt: string;
	items: PackagePreviewItem[];
}

export interface PackageImportedItem {
	kind: string;
	sourceCode: string;
	code: string;
	result: string;
	draftId: string | null;
	versionNumber: number | null;
}

/** ADR-045, ADR-092: what a person may do with a case's run now. */
export interface WorkflowActions {
	currentStepId: string | null;
	status: string | null;
	outcomes: string[] | null;
	canRunAgain: boolean;
	/** Why the checks cannot run again now: decided, waits-for-traveller or running. */
	runAgainProblem?: string | null;
	/** The checks an officer asked for again are running. */
	checkingAgain: boolean;
}

// ADR-052: citizen profile work against the country's home service (formerly the operations console).
export interface PersonDetails { givenNames: string; surname: string; dateOfBirth: string; nationality: string }
export interface FacePhoto { kind: 'passport' | 'live'; takenAt: string }
export interface DuplicateParty { travellerId: string; status: string; name: string | null; dateOfBirth: string | null; nationality: string | null; photos?: FacePhoto[] | null }
export interface DuplicateCase { id: string; score: number; status: string; createdAt: string; traveller: DuplicateParty; candidate: DuplicateParty; proposedBy: string | null; proposedReason: string | null; resolvedBy: string | null; reason: string | null }
export interface ContinuityCase {
	id: string; travellerId: string; change: string; status: string; reason: string; current: PersonDetails | null; proposed: PersonDetails | null;
	document: { id: string; documentType: string; issuingCountry: string; numberMasked: string; expiresOn: string; status: string; chipStatus: string; withoutChip?: boolean } | null;
	findings: string[]; createdAt: string; resolvedBy: string | null; decisionNote: string | null; photos?: FacePhoto[] | null;
}
/** ADR-079, ADR-083: a passport without a chip, or whose chip the phone could not read, checked by an officer of the traveller's home country. */
export interface PassportCase {
	id: string; travellerId: string; documentId: string; status: 'Open' | 'Accepted' | 'PictureRequested' | 'Refused'; createdAt: string; personal: PersonDetails | null;
	document: { id: string; documentType: string; issuingCountry: string; number: string | null; numberMasked: string; expiresOn: string; status: string; hasPagePicture: boolean; chipUnreadable?: boolean } | null;
	checks: { kind: string; outcome: string; mismatches: string[] | null }[]; photos: FacePhoto[]; reviewedBy: string | null; note: string | null; resolvedAt: string | null;
}
export interface DataRequestCase { id: string; travellerId: string; kind: string; status: string; reason: string; current: PersonDetails | null; proposed: PersonDetails | null; createdAt: string; decidedBy: string | null; decisionNote: string | null }
export interface TrustAnchor {
	id: string; issuingCountry: string; subject: string; thumbprint: string; notBefore: string; notAfter: string; source: string; status: string;
	importedBy: string; importedAt: string; approvedBy: string | null; approvedAt: string | null; crlThisUpdate: string | null; crlNextUpdate: string | null; revokedCount: number;
}
/** ADR-057: PKD sources and the history of pulls and uploads. */
export interface PkdSource {
	id: string; name: string; url: string; countries: string[]; enabled: boolean; pullEveryHours: number;
	lastPulledAt: string | null; lastSucceeded: boolean | null; lastResult: string | null; createdBy: string; createdAt: string;
}
export interface PkdRun {
	id: string; sourceId: string | null; origin: 'pull' | 'scheduled' | 'upload'; label: string; actor: string; ranAt: string; succeeded: boolean;
	certificates: number; staged: number; duplicates: number; skipped: number; crlsApplied: number; crlsIgnored: number; signers: string | null; problem: string | null;
}
export interface PkdOverview { sources: PkdSource[]; runs: PkdRun[]; allowedHosts: string[]; pendingApproval: number }
export interface ChainVerification { isIntact: boolean; eventsChecked: number; firstBrokenSequence: number | null; problem: string | null }
export interface HomeAdapter { id: string; name: string; direction: string; operations: string[]; processingLocations: string[]; timeoutSeconds: number }
export interface HomeAdapterHealth { adapterId: string; state: string; succeeded24h: number; failed24h: number; availabilityPercent24h: number | null; lastFailureAt: string | null; lastError: string | null }

/** ADR-063 (walkthrough item 13): one reason in the country's decision reason list. */
export type DecisionReason = { code: string; outcome: 'grant' | 'refuse'; label: Record<string, string> };

/** ADR-063 (walkthrough item 5): one of this country's earlier decisions on the same person. */
export type PreviousDecision = { applicationNumber: string; productCode: string; outcome: 'Grant' | 'Refuse'; stage: string; decidedAt: string; matchedOn: 'document' | 'identity' | 'both'; revoked: boolean };

/** OP item 16: a trip coming to this country ("Coming to us"). */
export interface ArrivingTrip {
	id: string; applicationId: string; applicationNumber: string; applicantName: string; nationality: string; arrivalDate: string; departureDate: string | null;
	mode: string; carrier: string | null; serviceNumber: string | null; purpose: string | null; stayDays: number | null; status: string; awaitingOfficer: boolean; requestedAt: string; photoId?: string | null;
}

/** OP item 16: one of this country's profile holders' trip clearance requests ("Our travellers"), status only. */
export interface OurTravellerTrip { id: string; travellerId: string; travellerName: string | null; destination: string; arrivalDate: string; status: string; requestedAt: string; hasPhoto?: boolean }

/** OP item 26: a workflow connection as the Connections page shows it; never the secret. */
export interface WorkflowConnectionDetails {
	baseUrl: string;
	allowedHost: string;
	description: string | null;
	authHeader: string | null;
	authScheme: string | null;
	secretConfigured: boolean;
	timeoutSeconds: number;
	personalData?: boolean;
}

export interface WorkflowConnectionChange {
	id: string;
	name: string;
	removal: boolean;
	details: WorkflowConnectionDetails;
	secretChanged: boolean;
	reason: string;
	proposedBy: string;
	proposedAt: string;
	status: 'Proposed' | 'Applied' | 'Rejected' | 'Superseded';
	decidedBy: string | null;
	decidedAt: string | null;
	decisionNote: string | null;
}

export interface WorkflowConnectionAdmin {
	name: string;
	source: 'deployment' | 'portal';
	current: WorkflowConnectionDetails | null;
	problem: string | null;
	pending: WorkflowConnectionChange | null;
	history: WorkflowConnectionChange[];
}

/** ADR-071: a message a workflow Notification step left for the signed-in officer. */
export interface StaffNotification {
	id: string;
	applicationId: string | null;
	applicationNumber: string | null;
	message: string;
	createdAt: string;
	readAt: string | null;
	/** Which message of the platform this is; none for a workflow's own text. */
	code?: string | null;
}

export interface StaffNotifications {
	unread: number;
	items: StaffNotification[];
}

/** ADR-098: the numbers in the menu. */
export interface MenuCounts {
	citizens: { count: number; late: boolean };
	foreign: { count: number; late: boolean };
	trips: { count: number; late: boolean };
}
