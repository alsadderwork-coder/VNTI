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
}

export interface CaseDetail {
	summary: CaseSummary;
	package: {
		subjectId: string;
		productCode: string;
		productVersion: number;
		expedited: boolean;
		applicant: { givenNames: string; surname: string; dateOfBirth: string; nationality: string };
		document: { documentType: string; issuingCountry: string; number: string; expiresOn: string; chipStatus: string };
		evidence: { kind: string; outcome: string; confidence: number | null; provider: string; observedAt: string }[];
		answers: Record<string, string>;
		disclosedFields: string[];
	};
	findings: { round: number; dimension: string; ruleId: string; outcome: string; explanation: string; evidenceRef: string | null }[];
	checks: { checkKind: string; status: string; resultCode: string; provider: string; reference: string | null; completedAt: string }[];
	events: { from: string | null; to: string; actor: string; reason: string | null; occurredAt: string }[];
	workflowLog: { stepId: string; stepType: string; outcome: string; detail: string | null; occurredAt: string }[];
	informationRequests: { id: string; question: string; status: string; requestedAt: string; respondBy: string; response: string | null; respondedAt: string | null }[];
	decision: { outcome: string; automated: boolean; decidedBy: string; reasonCode: string; reasonText: string | null; productVersionNumber: number; decidedAt: string } | null;
	payment: { amount: number; currency: string; status: string; completedAt: string | null } | null;
	authorisation: AuthorisationView | null;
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
}

export interface ProductVersionView {
	id: string;
	productCode: string;
	versionNumber: number;
	name: string;
	status: string;
	definitionJson: string;
	createdAt: string;
	publishedAt: string | null;
	publishedBy: string | null;
}

export interface VerifierView {
	id: string;
	clientId: string;
	name: string;
	claimSet: string;
	active: boolean;
	createdAt: string;
}
