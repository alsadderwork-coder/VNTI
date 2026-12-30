<script lang="ts">
	import { CircleCheck, CircleHelp, CircleX, ClipboardCheck, TriangleAlert } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { dimensions } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import { latestFindings, needsReview, rank } from './logic.js';

	let { d, ruleName, class: className }: { d: CaseDetail; ruleName: (f: CaseDetail['findings'][number]) => string; class?: string } = $props();
	const { t, status } = $derived(i18n(page.data.locale));
	const latest = $derived(latestFindings(d));
	const groups = $derived(
		dimensions
			.map((name) => ({ name, items: latest.findings.filter((f) => f.dimension === name) }))
			.filter((g) => g.items.length)
			.map((g) => ({ ...g, review: g.items.filter((f) => needsReview(f.outcome)).length, worst: Math.min(...g.items.map((f) => rank(f.outcome))) }))
			.sort((a, b) => a.worst - b.worst)
	);
	const version = $derived(d.summary.productVersion);
</script>

<CaseCard id="rules" icon={ClipboardCheck} title={t('case.rules')} description={latest.round > 1 ? t('case.findings.descriptionRound', { version, round: latest.round }) : t('case.findings.description', { version })} class={className}>
	<div class="@container flex-1">
	<div class="grid h-full gap-3 @md:grid-cols-2 @3xl:grid-cols-[repeat(var(--groups),minmax(0,1fr))]" style:--groups={groups.length}>
		{#each groups as g (g.name)}
			<div class={['rounded-lg border p-3 @md:last:odd:col-span-2 @3xl:last:odd:col-span-1', g.review && 'border-warning/40 bg-warning-subtle']}>
				<div class="mb-2 flex flex-wrap items-center justify-between gap-2">
					<h3 class="text-sm font-semibold">{status(g.name)}</h3>
					<Badge variant={g.review ? 'warning' : g.worst === 3 ? 'success' : 'secondary'}>{g.review ? t('case.rules.review', { count: g.review }) : g.worst === 3 ? status('Satisfied') : status('Unknown')}</Badge>
				</div>
				<ul class="grid gap-2">
					{#each g.items as f (f.ruleId)}
						<li class="flex gap-2 text-sm">
							{#if f.outcome === 'Satisfied'}<CircleCheck class="mt-0.5 size-4 shrink-0 text-success" aria-hidden="true" />
							{:else if f.outcome === 'NotSatisfied'}<CircleX class="mt-0.5 size-4 shrink-0 text-destructive" aria-hidden="true" />
							{:else if f.outcome === 'ReviewRequired'}<TriangleAlert class="mt-0.5 size-4 shrink-0 text-warning" aria-hidden="true" />
							{:else}<CircleHelp class="mt-0.5 size-4 shrink-0 text-muted-foreground" aria-hidden="true" />{/if}
							<div class="min-w-0 break-words">
								<span class="font-medium" title={f.ruleId}>{ruleName(f)}</span><span class={[f.outcome === 'Satisfied' ? 'sr-only' : 'text-xs font-medium']}>: {status(f.outcome)}</span>
								<div class="text-xs text-muted-foreground">{f.explanation}</div>
							</div>
						</li>
					{/each}
				</ul>
			</div>
		{/each}
	</div>
	</div>
</CaseCard>
