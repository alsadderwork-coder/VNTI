import type { CatalogueItem, CountryProfile, FirstApprovalPreview } from '#lib/types.js';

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
