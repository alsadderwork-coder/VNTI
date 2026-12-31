// ADR-073: the shared traveller home page content the operator publishes (texts keyed by language, English required).
export type LocalText = Record<string, string>;

export interface SharedNotice {
	title?: LocalText | null;
	text?: LocalText | null;
	level: 'info' | 'warning';
}

export interface SharedContent {
	hero?: { title?: LocalText | null; subtitle?: LocalText | null } | null;
	steps?: { title?: LocalText | null; text?: LocalText | null }[] | null;
	questions?: { question?: LocalText | null; answer?: LocalText | null }[] | null;
	notices?: SharedNotice[] | null;
	/** ADR-098: what a traveller agrees to with an application. */
	terms?: { text?: LocalText | null; version: number } | null;
	potentialCountries?: unknown;
}

export interface SharedContentView {
	version: number;
	publishedAt?: string;
	content: SharedContent;
}

/** The text in the page language, else English, else the first one given. */
export function local(text: LocalText | null | undefined, locale: string): string {
	if (!text) return '';
	return text[locale] || text.en || Object.values(text)[0] || '';
}

/** The terms as headings and paragraphs: an empty line ends a paragraph, a line with "## " is a heading (as in the operator portal). */
export function termsBlocks(text: string): { heading: boolean; text: string }[] {
	const blocks: { heading: boolean; text: string }[] = [];
	let open = false;
	for (const line of text.split('\n').map((l) => l.trim())) {
		if (line.startsWith('## ')) blocks.push({ heading: true, text: line.slice(3).trim() });
		else if (line && open) blocks[blocks.length - 1].text += `\n${line}`;
		else if (line) blocks.push({ heading: false, text: line });
		open = !!line && !line.startsWith('## ');
	}
	return blocks;
}
