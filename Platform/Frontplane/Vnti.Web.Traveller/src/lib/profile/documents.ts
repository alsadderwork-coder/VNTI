import type { AttachmentRequirement, CatalogueItem } from '#lib/types.js';
import { accepts } from '#lib/services.js';

/**
 * ADR-063 (walkthrough item 17): every document any member country asks for, by type, with the countries asking for
 * it. A type is required for the traveller only when one of the countries they chose requires it.
 */
export type DocumentType = {
	code: string;
	requirement: AttachmentRequirement;
	defaultLanguage: string | null | undefined;
	countries: string[];
	requiredBy: string[];
	mediaTypes: string[];
	maxSizeKb: number;
};

export function documentTypes(catalogue: CatalogueItem[], chosen?: string[]): DocumentType[] {
	const byCode = new Map<string, { item: CatalogueItem; r: AttachmentRequirement }[]>();
	for (const item of catalogue) {
		if (chosen && !chosen.includes(item.destination)) continue;
		for (const r of item.publication.attachments ?? []) byCode.set(r.code, [...(byCode.get(r.code) ?? []), { item, r }]);
	}
	return [...byCode.entries()]
		.map(([code, asks]) => {
			const common = asks.map((a) => accepts(a.r)).reduce((a, b) => a.filter((x) => b.includes(x)));
			return {
				code,
				requirement: asks[0].r,
				defaultLanguage: asks[0].item.publication.defaultLanguage,
				countries: [...new Set(asks.map((a) => a.item.destination))],
				requiredBy: [...new Set(asks.filter((a) => a.r.required).map((a) => a.item.destination))],
				mediaTypes: common.length ? common : [...new Set(asks.flatMap((a) => accepts(a.r)))],
				maxSizeKb: Math.min(...asks.map((a) => a.r.maxSizeKb))
			};
		})
		.sort((a, b) => b.requiredBy.length - a.requiredBy.length || a.code.localeCompare(b.code));
}
