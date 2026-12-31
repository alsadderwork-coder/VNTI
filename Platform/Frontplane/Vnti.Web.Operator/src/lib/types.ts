export interface CurrencyTotal {
	currency: string;
	governmentCollected: number;
	platformCollected: number;
	owedNow: number;
	settled: number;
}

export interface CountryOverview {
	country: string;
	name?: string | null;
	payments: number;
	paid: number;
	totals: CurrencyTotal[];
	lastPaymentAt?: string | null;
	lastSettledAt?: string | null;
}

export interface CheckoutLine {
	code: string;
	label: string;
	recipient: string;
	accountCode?: string | null;
	amount: number;
	taxRatePercent?: number | null;
}

export interface OperatorPayment {
	id: string;
	country: string;
	applicationNumber?: string | null;
	description: string;
	amount: number;
	currency: string;
	status: string;
	lines: CheckoutLine[];
	createdAt: string;
	paidAt?: string | null;
	checkoutId: string;
}

export interface OpenBalance {
	country: string;
	currency: string;
	governmentNet: number;
	platformNet: number;
	entries: number;
	from: string;
	to: string;
}

export interface StatementLine {
	recipient: string;
	lineCode: string;
	accountCode?: string | null;
	collected: number;
	chargedBack: number;
	net: number;
	tax: number;
}

export interface Statement {
	id: string;
	country: string;
	currency: string;
	from: string;
	to: string;
	governmentNet: number;
	platformNet: number;
	taxIncluded: number;
	entries: number;
	digest: string;
	status: 'prepared' | 'settled';
	preparedBy: string;
	preparedAt: string;
	transferReference?: string | null;
	transferredOn?: string | null;
	transferAmount?: number | null;
	recordedBy?: string | null;
	recordedAt?: string | null;
	body?: { lines: StatementLine[]; payments: number } | null;
}

export type LocalText = Record<string, string>;

export interface SharedContent {
	hero?: { title?: LocalText | null; subtitle?: LocalText | null } | null;
	steps?: { title?: LocalText | null; text?: LocalText | null }[] | null;
	questions?: { question?: LocalText | null; answer?: LocalText | null }[] | null;
	notices?: { title?: LocalText | null; text?: LocalText | null; level: string }[] | null;
	potentialCountries?: unknown;
	/** ADR-098: plain text; the version is the content version it was first published with. */
	terms?: { text?: LocalText | null; version?: number } | null;
}

export interface ContentVersion {
	id: string;
	versionNumber: number;
	status: 'draft' | 'published' | 'superseded';
	content: SharedContent;
	changeNote?: string | null;
	createdBy: string;
	createdAt: string;
	updatedBy?: string | null;
	updatedAt?: string | null;
	publishedBy?: string | null;
	publishedAt?: string | null;
	problems: string[];
}

export interface ContentState {
	published?: ContentVersion | null;
	draft?: ContentVersion | null;
	history: ContentVersion[];
}

export interface OperatorCountry {
	code: string;
	name?: string | null;
	hasSecret: boolean;
}
