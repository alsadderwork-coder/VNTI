import { api } from './api.js';
import type { SharedContentView } from '#lib/shared-content.js';

/**
 * ADR-073: the operator's shared home page content, as this country shows it (its hidden sections removed, its own
 * notice first). Null before the first publication or when the home service is down: the page keeps its built-in text.
 */
export const sharedContent = (): Promise<SharedContentView | null> =>
	api.anonymous<SharedContentView>('/shared-content').then(
		(r) => (r.ok && r.status === 200 && r.body && typeof r.body === 'object' ? r.body : null),
		() => null
	);

/** ADR-098: the version of the terms in force; 0 while the operator has published none and the built-in demo text shows. */
export const termsVersion = async (): Promise<number> => (await sharedContent())?.content.terms?.version ?? 0;

/** The version the traveller saw, from the form with the consent. */
export const acceptedTerms = (form: FormData): number => Number(form.get('termsVersion')) || 0;
