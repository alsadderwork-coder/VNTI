/** How long a payment is shown as being confirmed before the Pay button comes back. */
export const confirmForMs = 120_000;

/**
 * The payment page sends the traveller back with ?paid=<checkout>, a moment before the provider's signed confirmation
 * reaches the country. Until then that checkout is shown as being confirmed, without a Pay button, so nobody pays
 * twice. It changes only what this page shows: the country moves the case only on the signed confirmation.
 */
export function isConfirming(paid: string | null, checkoutUrl: string | null): boolean {
	return !!paid && !!checkoutUrl && URL.canParse(checkoutUrl) && new URL(checkoutUrl).pathname.split('/').at(-1) === paid;
}
