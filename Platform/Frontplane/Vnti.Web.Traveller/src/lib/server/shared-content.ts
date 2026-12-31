import { ApiError, message } from '@vnti/bff';
import { i18n } from '#lib/i18n.js';
import type { Locale } from '@vnti/ui/i18n';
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

/** Why an application was not sent; when the terms changed meanwhile, with the version to agree to now. */
export const refusedToSend = async (error: unknown, locale: Locale): Promise<{ error: string; termsVersion?: number }> =>
	error instanceof ApiError && error.code === 'terms-changed' ? { error: i18n(locale).t('consent.changed'), termsVersion: await termsVersion() } : { error: message(error) };

/** The version the traveller saw, from the form with the consent. */
export const acceptedTerms = (form: FormData): number => Number(form.get('termsVersion')) || 0;
