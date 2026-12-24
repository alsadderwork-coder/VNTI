import { enhance as kitEnhance, type SubmitFunction } from '$app/forms';
import { startBusy } from './busy.js';

/**
 * SvelteKit's `enhance` with the waiting screen (ADR-077): the page is covered from the submit until the answer is on
 * the page. Use it in place of the one in `$app/forms`; it takes the same callback.
 */
export function enhance(form: HTMLFormElement, submit?: SubmitFunction): { destroy: () => void } {
	const detach = kitEnhance(async (input) => {
		const done = startBusy();
		let cancelled = false;
		try {
			const answer = await submit?.({
				...input,
				cancel: () => {
					cancelled = true;
					input.cancel();
				}
			});
			if (cancelled) {
				done();
				return;
			}
			return async (options) => {
				try {
					await (answer ? answer(options) : options.update());
				} finally {
					done();
				}
			};
		} catch (error) {
			done();
			throw error;
		}
	})(form);
	return { destroy: () => detach?.() };
}
