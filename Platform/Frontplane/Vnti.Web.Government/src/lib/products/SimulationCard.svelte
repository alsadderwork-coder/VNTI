<script lang="ts">
	// FR-POL-010: synthetic cases against a version and the published one (moved from the Products page, 21 Dec 2026).
	import { FlaskConical } from '@lucide/svelte';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import type { PolicySimulation } from '#lib/types.js';

	let { sim, t, status }: { sim: PolicySimulation | null | undefined; t: (key: string, params?: Record<string, string | number>) => string; status: (s: string) => string } = $props();
</script>

{#if sim}
	<Card>
		<CardHeader icon={FlaskConical}>
			<CardTitle>{t('prod.sim.title', { product: sim.productCode, version: sim.versionNumber })}</CardTitle>
			<CardDescription>
				{t('prod.sim.synthetic')} {sim.comparedWithVersion ? t('prod.sim.compared', { version: sim.comparedWithVersion }) : t('prod.sim.noCompare')}
				{t('prod.sim.neverRefuses')}
			</CardDescription>
		</CardHeader>
		<CardContent>
			<Table columns={[t('prod.sim.case'), t('prod.sim.thisVersion'), ...(sim.comparedWithVersion ? [t('prod.published')] : []), t('prod.sim.notMet')]}>
					{#each sim.results as r (r.caseId)}
						<tr class={r.changed ? 'bg-warning/10' : ''}>
							<td><span>{r.description}</span>{#if r.changed}<Badge variant="warning" class="ms-2">{t('prod.sim.changed')}</Badge>{/if}</td>
							<td><Badge variant={r.route === 'AutoGrantEligible' ? 'success' : 'secondary'}>{status(r.route)}</Badge></td>
							{#if sim.comparedWithVersion}<td>{#if r.currentRoute}<Badge variant={r.currentRoute === 'AutoGrantEligible' ? 'success' : 'secondary'}>{status(r.currentRoute)}</Badge>{/if}</td>{/if}
							<td class="text-xs">
								{#each r.findings.filter((f) => f.outcome !== 'Satisfied') as f (f.ruleId)}
									<div><span class="font-mono">{f.ruleId}</span> {status(f.outcome)}: {f.explanation}</div>
								{/each}
							</td>
						</tr>
					{/each}
			</Table>
		</CardContent>
	</Card>
{/if}
