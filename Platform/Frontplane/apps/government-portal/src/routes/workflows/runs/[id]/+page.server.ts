import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { Catalogue } from '#lib/designer/types.js';
import type { Step } from '#lib/workflow.js';
import type { RunSummary } from '../+page.server.js';
import type { PageServerLoad } from './$types';

export type RunDetail = {
	run: RunSummary;
	workflow: Step[];
	history: { stepId: string; stepType: string; outcome: string; detail?: string | null; occurredAt: string }[];
	waits: { stepId: string; kind: string; eventName?: string | null; dueAt?: string | null; status: string; createdAt: string }[];
	facts: Record<string, string>;
};

export const load: PageServerLoad = async ({ locals, cookies, params }) => {
	requirePermission(locals, P.applicationsRead);
	const [detail, catalogue] = await Promise.all([
		api.call<RunDetail>(cookies, countryPath(`/workflow/runs/${params.id}`)).catch(onSessionEnd),
		// The catalogue needs products.manage; without it the canvas falls back to step ids.
		api.call<Catalogue>(cookies, countryPath('/workflow/catalogue')).catch(() => null)
	]);
	return { detail, catalogue };
};
