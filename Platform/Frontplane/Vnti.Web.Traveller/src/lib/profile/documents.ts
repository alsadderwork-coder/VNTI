import type { AttachmentRequirement, CatalogueItem, FirstApprovalPreview, ProfileView } from '#lib/types.js';
import { accepts } from '#lib/services.js';

/**
 * The statuses in which the home service still accepts corrected details and a removed passport (SvcProfile): the
 * identity check has not passed yet. The server decides; the pages use this to show the right controls.
 */
export const beforeIdentityCheck = (profile: Pick<ProfileView, 'status'>) => ['Incomplete', 'CorrectionRequired', 'IdentityPending'].includes(profile.status);

/** The passport in use is complete for the identity check: one without a chip also needs the picture of its page (ADR-079). */
export const passportReady = (profile: Pick<ProfileView, 'documents'>) => {
	const passport = profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P');
	return !!passport && (!passport.withoutChip || !!passport.hasPagePicture);
};

/** What differs between the passport and the typed details, once each: the name is one field for the traveller (ADR-083). */
export const differing = (mismatches: string[]) => [...new Set(mismatches.map((m) => (m === 'surname' || m === 'givenNames' ? 'name' : m)))];

/** The photo cut out of the picture of the passport page, for the traveller to check before the selfie (ADR-083). */
export const pagePortrait = (profile: Pick<ProfileView, 'documents'>) => {
	const passport = profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P' && d.withoutChip && d.hasPagePicture);
	return passport ? `/files/passport-portrait/${passport.id}` : null;
};

/** The identity check of this application is done (ADR-086): one made for an earlier application does not count. */
export const identityReady = (profile: Pick<ProfileView, 'status' | 'identityCheckDue'>) => profile.status === 'Active' && !profile.identityCheckDue;

/** Someone of the home country is looking at the profile: the traveller waits. */
export const underReview = (profile: Pick<ProfileView, 'status'>) => ['DuplicateReview', 'ContinuityReview', 'DocumentReview'].includes(profile.status);

/** The largest picture of a passport page the home service takes (ADR-079). */
export const MAX_PAGE_BYTES = 3 * 1024 * 1024;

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

type Asking = Pick<CatalogueItem, 'destination' | 'publication'>;

/** The home country's own approval, when it asks for documents: it is not among the services a traveller chooses. */
export function homeApprovalAsking(first: FirstApprovalPreview | null): Asking[] {
	if (first?.kind !== 'home' || !first.country || !first.publication?.attachments?.length) return [];
	return [{ destination: first.country, publication: first.publication }];
}

export function documentTypes(catalogue: Asking[], chosen?: string[]): DocumentType[] {
	const byCode = new Map<string, { item: Asking; r: AttachmentRequirement }[]>();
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
