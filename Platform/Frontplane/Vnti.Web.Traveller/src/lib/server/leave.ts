import { redirect } from '@sveltejs/kit';

/**
 * Sends the browser to a page outside this portal: the payment provider's checkout or the identity provider's capture
 * page. SvelteKit answers 500 to a redirect to another origin unless `external` allows it. The address must come from
 * the home service or this portal's own settings, never from the request.
 */
export function leaveTo(target: string): never {
	const url = new URL(target);
	if (url.protocol !== 'https:' && url.protocol !== 'http:') throw new Error(`Not a web address: ${url.protocol}`);
	redirect(303, url, { external: true });
}
