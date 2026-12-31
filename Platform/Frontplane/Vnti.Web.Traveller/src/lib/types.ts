export interface PersonalDetails {
	/** ADR-083: the name as one field, in the order of the passport; the parts are for the officers. */
	fullName?: string;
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
	/** The full number, only for the owner's document in use, so the form can show what was typed. */
	number?: string | null;
	expiresOn: string;
	status: string;
	chipStatus: string;
	addedAt: string;
	/** ADR-079: the traveller said this passport has no chip; an officer checks a picture of its page. */
	withoutChip?: boolean;
	hasPagePicture?: boolean;
	/** ADR-083: it has a chip, which the traveller's phone could not read, so an officer compares the picture of the page. */
	chipUnreadable?: boolean;
}

export interface EvidenceView {
	id: string;
	documentId: string | null;
	kind: string;
	outcome: string;
	confidence: number | null;
	provider: string;
	observedAt: string;
	/** ADR-063 (walkthrough item 6): the typed details the passport does not show (surname, givenNames, dateOfBirth, nationality). */
	mismatches?: string[] | null;
	/** ADR-077: why the check did not pass, as far as the traveller may know (not-on-register, details-differ, expired-on-register, document-rejected). */
	reasonCode?: string | null;
	/** ADR-083: recorded, and not a reason why the check did not pass. */
	informative?: boolean;
}

export interface ProfileView {
	travellerId: string;
	status: string;
	personal: PersonalDetails | null;
	documents: DocumentView[];
	evidence: EvidenceView[];
	names: NameView[];
	vettingBasis?: string | null;
	/** ADR-063: the nationality chosen when the account was created; the profile keeps it. */
	registeredNationality?: string | null;
	/** ADR-096: the name given at registration, while the profile has none yet. */
	registeredName?: string | null;
	/** ADR-051: postal address and phone. */
	contact?: ContactDetails | null;
	/** ADR-076: the passport photo and the selfie of the identity check, as the officers see them. */
	photos?: { kind: 'passport' | 'live'; takenAt: string }[] | null;
	/** ADR-079: the officer's check of a passport without a chip, with the note to the traveller. */
	passportCheck?: { status: 'Open' | 'Accepted' | 'PictureRequested' | 'Refused'; sentAt: string; decidedAt: string | null; note: string | null } | null;
	/** ADR-061: the residence permit this country's register confirmed (number masked). */
	residence?: { country: string; permitNumberMasked: string; validUntil: string } | null;
	/** ADR-086: a new application or a renewal needs a new identity check first. */
	identityCheckDue?: boolean;
	/** ADR-086: only in the answer to an identity check: whether it passed. */
	checkPassed?: boolean | null;
}

/** ADR-051: sent only to a destination whose service asks for it. */
export interface ContactDetails {
	addressLine1: string;
	addressLine2: string | null;
	city: string;
	region: string | null;
	postalCode: string | null;
	country: string;
	phone: string;
	/** ADR-098: the city of the country's own list, or that the traveller typed one that is not in it. */
	cityCode?: string | null;
	cityNotListed?: boolean;
}

/** ADR-098: the cities each member keeps for the address form, by its three-letter code. */
export type Cities = Record<string, { code: string; name: LocalText }[]>;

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
	mediaType?: string | null;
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
	/** ADR-040: translations of the label, and an explanation for the traveller. */
	labels?: LocalText | null;
	description?: LocalText | null;
	taxRatePercent?: number | null;
	exemptNationalities?: string[] | null;
}

/** ADR-040: service content in any number of languages; rich sections are document trees, never HTML. */
import type { LocalText, RichText } from '@vnti/ui/content-languages';
export type { LocalText, RichText };

export interface ServiceContent {
	summary?: LocalText | null;
	eligibility?: RichText | null;
	howToApply?: RichText | null;
	processing?: RichText | null;
	faq?: { question: LocalText; answer: RichText }[] | null;
}

export interface AttachmentRequirement {
	code: string;
	label: LocalText;
	hint?: LocalText | null;
	required: boolean;
	mediaTypes?: string[] | null;
	maxSizeKb: number;
}

/** A document the traveller uploaded; sent with one application only (ADR-040). */
export interface TravellerAttachment {
	id: string;
	destination: string;
	productCode: string;
	requirementCode: string;
	fileName: string;
	mediaType: string;
	sizeBytes: number;
	draftId: string | null;
	uploadedAt: string;
	sentAt: string | null;
}

export interface QuestionDefinition {
	id: string;
	label: string;
	kind: 'text' | 'number' | 'date' | 'choice';
	required: boolean;
	/** ADR-042: the label per language, a hint, and for a choice question the lookup it takes a code from. */
	labels?: LocalText | null;
	hint?: LocalText | null;
	lookup?: string | null;
}

/** ADR-042: one entry of a destination's lookup. */
export interface LookupOption {
	code: string;
	label: LocalText;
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
		/** none, optional or required; ADR-063 (walkthrough item 12): where it is taken, the financial documents go as files. */
		financialEvidence?: string | null;
		targets?: { standardHours: number | null; expeditedHours: number | null } | null;
		/** OP item 25: how the service uses the home or primary country's first approval: none, accepted or required. */
		firstApproval?: string | null;
		benefits?: { fastTrackLanes: boolean } | null;
		identity?: { employer?: boolean; employerRequired?: boolean; address?: boolean; addressRequired?: boolean } | null;
		/** ADR-033 R1: accepted travel document types (P passport, ID national identity card); absent means passport only. */
		travelDocuments?: string[] | null;
		/** ADR-033 R2: none, or linked to the destination's national ETA or eVisa system. */
		nationalAuthorisation?: string | null;
		/** ADR-033 R4: authorisation, or laneEnrolment (fast-track lanes, no visa effect). */
		kind?: string | null;
		/** ADR-040: what the traveller reads, uploads and may use. */
		content?: ServiceContent | null;
		attachments?: AttachmentRequirement[] | null;
		maxEntries?: number | null;
		platformFee?: { label: string; amount: number; expeditedAmount: number | null; scheduleVersion: string } | null;
		defaultLanguage?: string | null;
		lookups?: Record<string, LookupOption[]> | null;
		/** ADR-059: the forms this country set per applicant nationality, and whether adding it takes a payment. */
		forms?: import('@vnti/ui/applicant-form.svelte').ApplicantForm[] | null;
		paymentRequired?: boolean | null;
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
	/** ADR-034: the destination's identity session to complete, while its workflow waits. */
	identityCheckUrl?: string | null;
	/** O37: the documents to upload and the form to fill in with the answer. */
	informationRequest: {
		id: string;
		question: string;
		respondBy: string;
		documents?: { name: string; required: boolean }[] | null;
		form?: { code: string; name?: import('@vnti/ui/content-languages').LocalText | null; layout: import('@vnti/ui/applicant-form.svelte').FormLayout; defaultLanguage: string; lookups?: import('@vnti/ui/applicant-form.svelte').LookupOptions | null } | null;
	} | null;
	credentialJws: string | null;
	validUntil: string | null;
	createdAt: string;
	updatedAt: string;
	/** OpenID4VCI credential offer from the destination (openid-credential-offer://...), single use. */
	walletOffer: string | null;
	/** ADR-028: the traveller asked for this destination to be handled first among their own applications. */
	priority?: boolean;
	/** ADR-028: the earlier application this one renews. */
	renewsDraftId?: string | null;
	/** ADR-049: Destination, HomeApproval (the home country approves first) or Primary (the country chosen to decide first). */
	role?: 'Destination' | 'HomeApproval' | 'Primary';
	/** ADR-083: the answers of an unpaid application, to change it. */
	answers?: Record<string, string> | null;
	/** ADR-049: the fee was paid with the first approval. */
	prepaid?: boolean;
	/** ADR-063 (walkthrough item 13): the destination's decision reason code, its label in the destination's languages, and its note to the traveller. */
	decisionReason?: string | null;
	decisionReasonLabel?: Record<string, string> | null;
	decisionNote?: string | null;
	/** ADR-092: the question answered last and what was sent, to read back. */
	informationAnswer?: { requestId: string; question: string; response: string | null; answers: { label: string; value: string }[]; files: string[]; sentAt: string } | null;
	/** ADR-094: the last day of a suspension, and for 14 days when a suspension ended. */
	suspendedUntil?: string | null;
	reinstatedAt?: string | null;
}

/** ADR-049: one submission to several countries, with its external status only. */
export interface SubmissionView {
	id: string;
	firstApproval: 'Home' | 'Primary';
	firstApprover: string;
	paymentMode: 'perCountry' | 'single';
	status: 'PaymentRequired' | 'InProgress' | 'ActionRequired' | 'Completed' | 'NotApproved' | 'Withdrawn';
	completedAt: string | null;
	cardReleasedAt: string | null;
	createdAt: string;
	applications: DraftView[];
	/** ADR-051: the traveller's one open application, to which countries can be added. */
	open?: boolean;
	/** ADR-051: the first approval's validity, never past the expiry of its travel document. */
	approvedUntil?: string | null;
	/** ADR-074: main status (in progress until every country decides) and sub status. */
	main?: 'InProgress' | 'Completed';
	/** ADR-083: Draft until the application is paid; the officers do not see it. */
	subStatus?: 'Draft' | 'AwaitingPayment' | 'FirstApprovalReview' | 'UnderReview' | 'ActionNeeded' | 'PartiallyApproved' | 'Approved' | 'Refused' | 'Withdrawn' | 'Expired';
}

/** ADR-049: who approves first, before submitting. */
export interface FirstApprovalPreview {
	kind: 'home' | 'primary' | 'none';
	country: string | null;
	productCode: string | null;
	productName: string | null;
	publication: CatalogueItem['publication'] | null;
	/** ADR-061: member countries that take this traveller's application only after a member's border confirmed them in person. */
	needsInPersonCheck?: string[] | null;
}

/** ADR-028: what each participating country offers. */
export interface CountryProfile {
	country: string;
	/** ADR-063 (walkthrough item 12): as the hosting country, document types it does not send to a destination, "CC:type". */
	withheldDocuments?: string[] | null;
	participation: 'full' | 'lanesOnly';
	nationalityCode: string | null;
	fastTrackLanes: string | null;
	publishedAt: string;
	/** ADR-049: may decide first for citizens of countries that are not members. */
	acceptsNonMemberNationals?: boolean;
	/** ADR-051: days after a refusal before the country can be asked again; its traveller portal. */
	reapplyAfterDays?: number;
	travellerPortalUrl?: string | null;
	/** ADR-077: the colours the country chose in its settings; without them its flag's apply. */
	colours?: { primary: string | null; accent: string | null; sidebar: string | null } | null;
}

export interface Employer {
	organisation: string;
	role: string;
	country: string;
	registrationNumber: string | null;
	/** Ahmad 22 December 2026: employed, selfEmployed, investor, unemployed, retired or student; absent on older records (employed). */
	status?: string | null;
}

export interface CardDestination {
	destination: string;
	productCode: string;
	authorisationReference: string | null;
	validUntil: string | null;
	fastTrack: boolean;
	fastTrackLanes: string | null;
	credentialJws: string | null;
}

/** ADR-028: one view of every valid authorisation; each stays signed by its own destination. */
export interface CombinedCard {
	givenNames: string;
	surname: string;
	dateOfBirth: string;
	nationality: string;
	documentIssuingCountry: string | null;
	documentNumberMasked: string | null;
	documentExpiresOn: string | null;
	destinations: CardDestination[];
	generatedAt: string;
	card: CardView | null;
}

/** ADR-035: physical card order at the home country's card bureau. */
export interface CardPrintOrderView {
	id: string;
	cardVersion: number;
	reason: 'first-issue' | 'reprint';
	status: 'Requested' | 'Submitted' | 'Printed' | 'Dispatched' | 'Delivered' | 'Failed';
	detail: string | null;
	requestedAt: string;
	updatedAt: string;
	/** ADR-082: where the card goes. */
	delivery: { addressLine1: string; city: string; country: string } | null;
}

/** ADR-035: the traveller's pre-clearance card, issued by the home service. */
export interface CardView {
	cardNumber: string;
	cardVersion: number;
	homeCountry: string;
	status: 'Active' | 'Superseded' | 'Cancelled';
	issuedAt: string;
	validUntil: string;
	physicalCards: boolean;
	/** ADR-082: whether a printed card can be ordered now, and why not. */
	canOrder: boolean;
	orderBlocked: 'undecided' | 'open-order' | null;
	/** ADR-082: offered in the app. */
	phoneWallet: boolean;
	printOrders: CardPrintOrderView[];
	/** ADR-096: the photo on the card: from the passport chip, else the one of the identity check. */
	photo?: 'passport' | 'live' | null;
}

/** ADR-041: a trip the traveller declared and the destination's pre-travel answer. */
export interface TripView {
	id: string;
	draftId: string;
	destination: string;
	applicationNumber: string | null;
	mode: 'air' | 'sea' | 'land';
	carrier: string | null;
	serviceNumber: string | null;
	arrivalDate: string;
	bookingReference: string | null;
	status: 'checking' | 'clear' | 'actionNeeded' | 'waitingEntryRight' | 'cancelled';
	reasons: string[];
	checkedAt: string | null;
	createdAt: string;
	departureDate?: string | null;
	purpose?: string | null;
	stayDays?: number | null;
	identityRechecked?: boolean;
	/** ADR-087: the entry right this trip waited or waits for. */
	entryRight?: TravellerEntryRight | null;
}

/** ADR-063: one granted authorisation a trip clearance can be asked under, with the destination's window and purposes. */
export interface TripClearanceOption {
	draftId: string;
	destination: string;
	applicationNumber: string | null;
	windowHours: number;
	maxStayDays: number;
	purposes: { code: string; label: LocalText }[];
	/** ADR-074: entry types the destination sells this nationality at trip time (none when it needs none). */
	entryTypes?: EntryTypeOffer[] | null;
	entryRights?: TravellerEntryRight[] | null;
	/** False while the nationality needs an entry right and holds no usable one. */
	entryRightReady?: boolean;
	/** ADR-093: the passport the approval is linked to. */
	passport?: { number: string; fullName: string; issuingCountry: string; expiresOn: string; replaced: boolean } | null;
}

export interface EntryTypeOffer {
	code: string;
	label: LocalText;
	description?: LocalText | null;
	fee: number;
	currency: string;
	entries: number | null;
	stayDays: number;
	validDays: number | null;
}

export interface TravellerEntryRight {
	id: string;
	draftId: string;
	destination: string;
	typeCode: string;
	status: 'requested' | 'payment-required' | 'applying' | 'issued' | 'refused' | 'used-up' | 'expired';
	number: string | null;
	checkoutUrl: string | null;
	evisaReference: string | null;
	entriesAllowed: number | null;
	entriesUsed: number;
	stayDays: number;
	validUntil: string | null;
	reason: string | null;
	createdAt: string;
}
