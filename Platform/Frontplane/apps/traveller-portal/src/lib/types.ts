export interface PersonalDetails {
	givenNames: string;
	surname: string;
	dateOfBirth: string;
	nationality: string;
}

export interface DocumentView {
	id: string;
	documentType: string;
	issuingCountry: string;
	numberMasked: string;
	expiresOn: string;
	status: string;
	chipStatus: string;
	addedAt: string;
}

export interface EvidenceView {
	id: string;
	documentId: string | null;
	kind: string;
	outcome: string;
	confidence: number | null;
	provider: string;
	observedAt: string;
}

export interface ProfileView {
	travellerId: string;
	status: string;
	personal: PersonalDetails | null;
	documents: DocumentView[];
	evidence: EvidenceView[];
	names: NameView[];
}

export interface NameView {
	id: string;
	script: string;
	purpose: string;
	givenNames: string;
	surname: string;
	transliterationScheme: string | null;
	addedAt: string;
}

export interface DocumentTypeView {
	code: string;
	label: string;
	travelDocument: boolean;
}

export interface FinancialDocumentView {
	id: string;
	method: string;
	fileName: string;
	status: string;
	documentClass: string | null;
	issues: { code: string; detail: string }[];
	assertions: {
		currency: string | null;
		periodStart: string | null;
		periodEnd: string | null;
		averageBalance: number | null;
		recurringIncome: boolean | null;
		monthlyIncome: number | null;
		sourceVerified: boolean | null;
	} | null;
	uploadedAt: string;
}

export interface FeeLineDefinition {
	code: string;
	label: string;
	amount: number;
	appliesWhen: string;
}

export interface QuestionDefinition {
	id: string;
	label: string;
	kind: 'text' | 'number' | 'date';
	required: boolean;
}

export interface CatalogueItem {
	destination: string;
	productCode: string;
	version: number;
	name: string;
	publication: {
		description: string;
		currency: string;
		fees: FeeLineDefinition[];
		questions: QuestionDefinition[];
		validityDays: number;
		maxStayDays: number;
		expediteAvailable: boolean;
		reconsiderationDays?: number | null;
		targets?: { standardHours: number | null; expeditedHours: number | null } | null;
	};
	publishedAt: string;
}

export interface FeeQuote {
	currency: string;
	lines: { code: string; label: string; amount: number; recipient?: string | null; exempted?: boolean }[];
	total: number;
}

export interface DraftView {
	id: string;
	submissionId: string;
	destination: string;
	productCode: string;
	productVersion: number;
	expedited: boolean;
	status: string;
	applicationNumber: string | null;
	nextAction: string | null;
	quote: FeeQuote | null;
	checkoutUrl: string | null;
	informationRequest: { id: string; question: string; respondBy: string } | null;
	credentialJws: string | null;
	validUntil: string | null;
	createdAt: string;
	updatedAt: string;
	/** OpenID4VCI credential offer from the destination (openid-credential-offer://...), single use. */
	walletOffer: string | null;
}
