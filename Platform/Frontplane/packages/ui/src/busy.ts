import { readonly, writable } from 'svelte/store';

/**
 * ADR-077 (Ahmad 24 December 2026): while the system works on something the user asked for, the whole page is covered and
 * says so (busy-overlay.svelte, once in each root layout). Forms report here by themselves (form-ux.ts for forms the
 * browser posts, enhance.ts for forms a page handles); a page's own upload uses `whileBusy`. Background work the user
 * does not wait for, such as the workflow designer saving a drag, must not.
 */
const running = writable(0);

/** How many operations the user is waiting for. */
export const busy = readonly(running);

/** Covers the page until the returned function is called; calling it again does nothing. */
export function startBusy(): () => void {
	let ended = false;
	running.update((n) => n + 1);
	return () => {
		if (ended) return;
		ended = true;
		running.update((n) => n - 1);
	};
}

/** Covers the page while `work` runs, whether it succeeds or not. */
export async function whileBusy<T>(work: () => Promise<T>): Promise<T> {
	const done = startBusy();
	try {
		return await work();
	} finally {
		done();
	}
}
