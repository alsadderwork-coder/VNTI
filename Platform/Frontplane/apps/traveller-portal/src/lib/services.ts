import type { AttachmentRequirement, CatalogueItem, FeeLineDefinition, LocalText } from './types.js';

/** ADR-040 helpers shared by the service page and the apply page. */
export const text = (value: LocalText | null | undefined, locale: string) => (locale === 'ar' && value?.ar ? value.ar : (value?.en ?? ''));

export const feeLabel = (fee: FeeLineDefinition, locale: string) => (locale === 'ar' && fee.labelAr ? fee.labelAr : fee.label);

export const serviceKey = (item: Pick<CatalogueItem, 'destination' | 'productCode'>) => `${item.destination}:${item.productCode}`;

/** The traveller's indicative total: government lines that apply, less exemptions, plus the platform fee. */
export function indicativeTotal(item: CatalogueItem, expedited: boolean, nationality?: string | null) {
	const p = item.publication;
	const lines = p.fees.filter((f) => (f.appliesWhen === 'always' || (expedited && f.appliesWhen === 'expedited')) && !(nationality && f.exemptNationalities?.includes(nationality)));
	const platform = p.platformFee ? (expedited && p.platformFee.expeditedAmount !== null ? p.platformFee.expeditedAmount : p.platformFee.amount) : 0;
	return lines.reduce((sum, f) => sum + f.amount, 0) + platform;
}

export const ALL_TYPES = ['application/pdf', 'image/jpeg', 'image/png'];

export const accepts = (r: AttachmentRequirement) => (r.mediaTypes?.length ? r.mediaTypes : ALL_TYPES);

export const typeNames = (r: AttachmentRequirement) => accepts(r).map((t) => (t === 'application/pdf' ? 'PDF' : t === 'image/png' ? 'PNG' : 'JPEG')).join(', ');
