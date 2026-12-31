<!-- ADR-049, ADR-090: this country's own risk level and the cell of the matrix it was read from. ADR-095: only the level goes to other countries, when the country says so. -->
<script lang="ts">
	import { Check, Gauge } from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import More from './More.svelte';

	let { risk, shared = false, class: className }: { risk: NonNullable<CaseDetail['risk']>; shared?: boolean; class?: string } = $props();
	const { t, f: fmt } = $derived(i18n(page.data.locale));
	const levels = ['low', 'medium', 'high', 'critical'] as const;
	const paint: Record<string, string> = { low: 'bg-success/20', medium: 'bg-warning/25', high: 'bg-destructive/25', critical: 'bg-destructive/50' };
	const chosen: Record<string, string> = { low: 'border-success bg-success-subtle', medium: 'border-warning bg-warning-subtle', high: 'border-destructive bg-destructive/10', critical: 'border-destructive bg-destructive/25' };
	const grid = $derived(risk.grid);
	const steps = $derived(grid ? Array.from({ length: grid.size }, (_, i) => i + 1) : []);
	// The levels this matrix uses, so that a country with three levels sees three.
	const used = $derived(grid ? levels.filter((l) => grid.cells.includes(l) || l === risk.level) : levels);
	const nameOf = (axis: 'likelihood' | 'severity', step: number) => (axis === 'likelihood' ? grid?.likelihoodLabels : grid?.severityLabels)?.[step - 1] ?? t(`risk.${axis}.${grid?.size}.${step}` as never);
	const score = $derived(t('case.riskScore', { level: t(`risk.level.${risk.level}`), likelihood: risk.likelihood, severity: risk.severity }));
</script>

<CaseCard id="risk" icon={Gauge} title={t('case.riskLevel')} description={t('case.riskOwnShort')} class={className}>
	<ul class="flex gap-1" aria-label={t('case.riskLevel')}>
		{#each used as l (l)}<li aria-current={l === risk.level ? 'true' : undefined} class={['min-w-0 flex-1 rounded-md border px-1 py-1 text-center text-xs', l === risk.level ? ['font-semibold', chosen[l]] : 'bg-muted text-muted-foreground']}>{t(`risk.level.${l}`)}</li>{/each}
	</ul>
	{#if grid}
		<div role="img" aria-label={score} class="grid gap-1" style:grid-template-columns={`repeat(${grid.size}, minmax(0, 1fr))`}>
			{#each [...steps].reverse() as severity (severity)}
				{#each steps as likelihood (likelihood)}
					{@const level = grid.cells[(likelihood - 1) * grid.size + severity - 1]}
					{@const here = likelihood === risk.likelihood && severity === risk.severity}
					<div title={`${nameOf('likelihood', likelihood)}, ${nameOf('severity', severity)}: ${t(`risk.level.${level}`)}`} class={['flex h-5 items-center justify-center rounded', paint[level], here && 'outline-2 outline-foreground']}>{#if here}<Check class="size-3.5" />{/if}</div>
				{/each}
			{/each}
		</div>
	{/if}
	<p class="text-sm">{grid ? `${nameOf('likelihood', risk.likelihood)}, ${nameOf('severity', risk.severity)}` : score}</p>
	{#if risk.matched.length}
		<ul class="grid gap-1 text-sm">
			{#each risk.matched as m (m.id)}<li><span class="font-medium">{m.name}</span> <span class="text-xs text-muted-foreground">({t(`risk.${m.axis === 'cell' ? 'score' : m.axis}` as never)} {m.score})</span><div class="text-xs text-muted-foreground">{m.explanation}</div></li>{/each}
		</ul>
	{:else}<p class="text-sm text-muted-foreground">{t('case.riskNone')}</p>{/if}
	<More label={t('case.risk.about')}>
		{#if grid}<p>{t('case.risk.up')}. {t('case.risk.right')}.</p>{/if}
		<p>{#if risk.matrix}{t('case.riskMatrix')} <code dir="ltr">{risk.matrix}</code>{/if}{`${risk.matrix ? ', ' : ''}${fmt.dateTime(risk.assessedAt)}. ${t('case.riskOwn')}${shared ? ` ${t('case.riskShared')}` : ''}`}</p>
	</More>
</CaseCard>
