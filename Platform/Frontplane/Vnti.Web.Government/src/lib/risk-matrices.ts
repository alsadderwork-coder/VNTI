import type { RiskMatrix } from '#lib/settings/RiskMatrixEditor.svelte';

/** ADR-069: one version of a named risk matrix of the country's library. */
export type RiskMatrixVersion = {
	id: string;
	code: string;
	versionNumber: number;
	status: 'Draft' | 'AwaitingApproval' | 'Published' | 'Retired';
	body: { name: Record<string, string>; description?: string | null; matrix: RiskMatrix };
	changeNote?: string | null;
	createdBy: string;
	createdAt: string;
	submittedBy?: string | null;
	submittedAt?: string | null;
	publishedBy?: string | null;
	publishedAt?: string | null;
};

/** The latest published version of a code, as the designer lists it. */
export type RiskMatrixEntry = { code: string; version: number; name: Record<string, string>; description?: string | null; criteria: number; size: number };

export type RiskMatrixLibrary = { versions: RiskMatrixVersion[]; published: RiskMatrixEntry[] };
