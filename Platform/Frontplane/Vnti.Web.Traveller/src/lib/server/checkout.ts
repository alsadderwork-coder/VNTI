import { api } from '#lib/server/api.js';
import type { DraftView, TripView } from '#lib/types.js';

/**
 * Ahmad 22 December 2026: paying should feel like a real provider. After a step that leads to a payment, the portal
 * waits briefly for the country to open its checkout and sends the browser straight to the provider's payment page
 * (SimPay on the local stack), which returns to the portal when done. Null when no checkout opened in time: the
 * traveller then finds the Pay button on the page.
 */
async function poll(probe: () => Promise<string | null | undefined>, timeoutMs = 8000, everyMs = 500): Promise<string | null> {
	const until = Date.now() + timeoutMs;
	while (Date.now() < until) {
		// A url: go there. Null: settled with nothing to pay, stop waiting. Undefined: still being worked out.
		const url = await probe().catch(() => undefined);
		if (url !== undefined) return url;
		await new Promise((r) => setTimeout(r, everyMs));
	}
	return null;
}

/** Applications the countries have not answered yet; one of them may still open a checkout. */
const unsettled = new Set(['Draft', 'Submitting', 'Submitted']);

type Cookies = Parameters<typeof api.call>[0];

/** The checkout of the first application of the traveller that is waiting for payment (the home fee after a submission). */
export const applicationCheckout = (cookies: Cookies) =>
	poll(async () => {
		const drafts = await api.call<DraftView[]>(cookies, '/api/traveller/applications');
		const due = drafts.find((d) => d.status === 'PaymentRequired' && d.checkoutUrl)?.checkoutUrl;
		if (due) return due;
		return drafts.some((d) => unsettled.has(d.status)) ? undefined : null;
	}, 30_000);

/** ADR-087: the checkout of the entry right a trip waits for, after the trip's identity check passed. */
export const entryRightCheckout = (cookies: Cookies, tripId: string) =>
	poll(async () => {
		const trip = (await api.call<TripView[]>(cookies, '/api/traveller/trips')).find((t) => t.id === tripId);
		const right = trip?.entryRight;
		if (trip?.status !== 'waitingEntryRight' || !right) return null;
		if (right.status === 'payment-required' && right.checkoutUrl) return right.checkoutUrl;
		return right.status === 'requested' || right.status === 'payment-required' ? undefined : null;
	});
