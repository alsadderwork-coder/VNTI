import type { CatalogueItem, CountryProfile, FirstApprovalPreview, SubmissionView } from '#lib/types.js';

/**
 * The countries a traveller can choose, one service each (ADR-053). A lanes-only country takes no visa applications but
 * may offer a lane enrolment (ADR-033 R4). ADR-063 (walkthrough item 16): a member country's citizen never chooses
 * their own country; it approves first by itself. Countries already in the open application are left out.
 */
export function offeredServices(catalogue: CatalogueItem[], countries: CountryProfile[], firstApproval: FirstApprovalPreview | null, included: Iterable<string> = []): CatalogueItem[] {
	const closed = new Set(countries.filter((c) => c.participation === 'lanesOnly').map((c) => c.country));
	const already = new Set(included);
	const ownCountry = firstApproval?.kind === 'home' ? firstApproval.country : null;
	const offered = catalogue.filter((c) => (!closed.has(c.destination) || c.publication.kind === 'laneEnrolment') && !already.has(c.destination) && c.destination !== ownCountry);
	const perCountry = new Map<string, CatalogueItem>();
	for (const item of offered) {
		const current = perCountry.get(item.destination);
		if (!current || (current.publication.kind === 'laneEnrolment' && item.publication.kind !== 'laneEnrolment')) perCountry.set(item.destination, item);
	}
	return [...perCountry.values()];
}

// A country whose request ended can be asked again; an expired authorisation is renewed instead (ADR-051 decision 4).
const ended = new Set(['Refused', 'NotAccepted', 'NotForwarded', 'Withdrawn', 'Revoked']);

/** The countries already in the open application. */
export const includedCountries = (open: SubmissionView | null) =>
	[...new Set((open?.applications ?? []).filter((a) => a.role !== 'HomeApproval' && !ended.has(a.status)).map((a) => a.destination))];

/** What can still be added to the open application; empty when every member country is in it. */
export const addableServices = (catalogue: CatalogueItem[], countries: CountryProfile[], firstApproval: FirstApprovalPreview | null, open: SubmissionView | null) =>
	offeredServices(catalogue, countries, firstApproval, includedCountries(open));

/**
 * ADR-096, ADR-098: whether a country can still be added to the open application ("add") or every member is in it
 * ("all"). Null for a closed application or a draft, and when there is no list of countries to say it from.
 */
export function moreCountries(catalogue: CatalogueItem[], countries: CountryProfile[], firstApproval: FirstApprovalPreview | null, sub: SubmissionView | undefined): 'add' | 'all' | null {
	if (!sub?.open || sub.subStatus === 'Draft' || catalogue.length === 0) return null;
	return addableServices(catalogue, countries, firstApproval, sub).length > 0 ? 'add' : 'all';
}
