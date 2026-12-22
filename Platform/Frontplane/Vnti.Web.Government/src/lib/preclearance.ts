import type { ProductVersionView } from '#lib/types.js';

/**
 * The country's pre-clearance service among its products (22 Dec 2026): one with a published version first,
 * a code ending in -PRECLEARANCE before others, then the most recently created. The others are returned too,
 * so nothing a country imported or cloned is hidden (A367).
 */
export function mainService(products: ProductVersionView[]) {
	const codes = [...new Set(products.map((p) => p.productCode))];
	const versions = (code: string) => products.filter((p) => p.productCode === code).sort((a, b) => b.versionNumber - a.versionNumber);
	const latest = (code: string) => Math.max(...versions(code).map((v) => Date.parse(v.createdAt)));
	const rank = (code: string) => [versions(code).some((v) => v.status === 'Published') ? 0 : 1, code.toUpperCase().endsWith('-PRECLEARANCE') ? 0 : 1];
	const ordered = codes.sort((a, b) => {
		const [ra, rb] = [rank(a), rank(b)];
		return ra[0] - rb[0] || ra[1] - rb[1] || latest(b) - latest(a);
	});
	const code = ordered[0];
	if (!code) return null;
	const all = versions(code);
	return {
		code,
		versions: all,
		live: all.find((v) => v.status === 'Published') ?? null,
		pending: all.filter((v) => v.status === 'Draft' || v.status === 'AwaitingApproval'),
		others: ordered.slice(1).map((c) => ({ code: c, latest: versions(c)[0] }))
	};
}
