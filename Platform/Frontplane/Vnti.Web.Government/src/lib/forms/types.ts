import type { LocalText } from '@vnti/ui/content-languages';
import type { FormLayout } from '@vnti/ui/applicant-form.svelte';

/** ADR-059: the country's forms library, as the node returns it. */
export interface CountryFormSummary {
	code: string;
	name: LocalText;
	description: string | null;
	fields: number;
	usedBy: string[];
	updatedBy: string;
	updatedAt: string;
}

export interface CountryFormView {
	code: string;
	name: LocalText;
	description: string | null;
	layout: FormLayout;
	usedBy: string[];
	createdBy: string;
	createdAt: string;
	updatedBy: string;
	updatedAt: string;
	version: number;
}

export const FORM_CODE = /^[A-Z][A-Z0-9-]{1,39}$/;
