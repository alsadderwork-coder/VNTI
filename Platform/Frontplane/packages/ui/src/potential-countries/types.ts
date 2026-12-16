/**
 * Shape of potential-countries.json, the research data behind the "Potential member countries" page.
 * The research thread owns the content and its contract (docs/research/potential-countries/README.md);
 * the page reads every list from the file, so a new version needs no code change.
 */
export interface Source {
	title: string;
	url: string;
}

export interface Dimension {
	score: number;
	lowConfidence: boolean;
	justification: string;
	sources: Source[];
}

export interface ProfileField {
	finding: string;
	evidence: string;
	labels: string[];
	confidence: string[];
	sources: Source[];
}

export interface Country {
	iso2: string;
	name: string;
	researchGroup: string;
	continent: string;
	subRegion: string;
	blocs: string[];
	researchDepth: string;
	tier: string;
	score: {
		dimensions: Record<string, Dimension>;
		total: number;
		totalWithoutD2: number;
		propositionType: string;
	};
	profile: Record<string, ProfileField>;
	conclusions: string[];
}

export interface Agreement {
	name: string;
	category: string;
	region: string;
	participants: string;
	institution: string;
	informationExchanged: string;
	legalBasis: string;
	status: string;
	evidence: string;
	sources: Source[];
	confidence: string;
	relevanceToVnti: string;
	howItSupportsVnti: string;
}

export interface Programme {
	id: string;
	name: string;
	operator: string;
	model: string;
	countries: string;
	eligibility: string;
	scale: string;
	fee: string;
	validity: string;
	benefit: string;
	visaEffect: string;
	decisions: string;
	dataModel: string;
	credential: string;
	sources: Source[];
	confidence: string;
}

export interface PotentialCountries {
	meta: {
		title: string;
		version: string;
		asOf: string;
		status: string;
		publicContent?: string;
		evidenceLabels: Record<string, string>;
		confidence: Record<string, string>;
		tiers: Record<string, string>;
		propositionTypes: Record<string, string>;
		researchGroups: string[];
		caveats: string[];
		researchDepth: Record<string, string>;
	};
	scoringDimensions: { code: string; name: string; levels: Record<string, string> }[];
	countries: Country[];
	agreements: Agreement[];
	benchmark: {
		programmes: Programme[];
		featureMatrix: { feature: string; values: Record<string, string> }[];
	};
	keyFindings: string[];
	/** Added in data v2.2; older files have no pricing section. */
	pricing?: Pricing;
}

export interface Pricing {
	status: string;
	feeModel: { line: string; setBy: string; paidTo: string; notes: string }[];
	governmentRevenue: string[];
	principles: string[];
	benchmarkFees: {
		programme: string;
		fee: string;
		validityYears: number | null;
		perYear: string;
		source: string;
		confidence: string;
	}[];
	sources?: string[];
}

/** Per-year cost in USD when the text states one ("USD 24", "US USD 14 (US example)") or says free; otherwise null. */
export function perYearUsd(text: string): number | null {
	if (/^\s*free\b/i.test(text)) return 0;
	const match = /USD\s*([\d,]+(?:\.\d+)?)/.exec(text);
	return match ? Number(match[1].replace(/,/g, '')) : null;
}

/** Text split into plain runs and Markdown links; any other Markdown is stripped. */
export type Segment = { text: string; href?: string };

const linkPattern = /\[([^\]]+)\]\((https?:\/\/[^\s)]+)\)/g;

function strip(text: string): string {
	return text.replace(/\*\*|__|`/g, '').replace(/(^|\s)[*_](\S[^*_]*\S|\S)[*_](?=\s|$|[.,;:])/g, '$1$2').replace(/^#+\s*/gm, '');
}

export function segments(text: string | null | undefined): Segment[] {
	const value = text ?? '';
	const out: Segment[] = [];
	let last = 0;
	for (const match of value.matchAll(linkPattern)) {
		if (match.index > last) out.push({ text: strip(value.slice(last, match.index)) });
		out.push({ text: strip(match[1]), href: match[2] });
		last = match.index + match[0].length;
	}
	if (last < value.length) out.push({ text: strip(value.slice(last)) });
	return out;
}

export const notResearched = (field: ProfileField | undefined) => !field || field.finding.trim().toLowerCase().startsWith('not researched');
