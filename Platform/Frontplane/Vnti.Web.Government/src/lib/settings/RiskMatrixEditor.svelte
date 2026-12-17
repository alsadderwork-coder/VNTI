<script lang="ts" module>
	import type { ConditionGroup } from '#lib/workflow.js';

	export type RiskCriterion = { id: string; name: string; axis: 'likelihood' | 'severity'; score: number; when: ConditionGroup };
	export type RiskMatrix = { criteria: RiskCriterion[]; mediumFrom: number; highFrom: number; criticalFrom: number };
</script>

<script lang="ts">
	import { inputClass } from '@vnti/ui/input.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Label from '@vnti/ui/label.svelte';
	import { Plus, X } from '@lucide/svelte';
	import ConditionBuilder from '#lib/designer/ConditionBuilder.svelte';
	import type { FactDescriptor } from '#lib/designer/types.js';

	/**
	 * ADR-049 decision 5: the country's risk rules after AMAN's risk matrix. Each criterion is a condition over the
	 * case's facts that scores 1 to 5 on likelihood or severity; the level is likelihood times severity against the bands.
	 */
	let {
		matrix = $bindable(),
		facts,
		operators,
		locale,
		t,
		readonly = false
	}: {
		matrix: RiskMatrix;
		facts: FactDescriptor[];
		operators: Record<string, string[]>;
		locale: 'en' | 'ar';
		t: (key: string, params?: Record<string, string | number>) => string;
		readonly?: boolean;
	} = $props();

	const field = inputClass;
	const usable = $derived(facts.filter((f) => !f.field.startsWith('http.') && !f.field.startsWith('risk.')));

	function add() {
		const next = matrix.criteria.length + 1;
		matrix = { ...matrix, criteria: [...matrix.criteria, { id: `r${Date.now().toString(36)}${next}`, name: '', axis: 'likelihood', score: 3, when: { combine: 'and', rules: [] } }] };
	}
	function remove(i: number) {
		matrix = { ...matrix, criteria: matrix.criteria.filter((_, j) => j !== i) };
	}
	const level = (score: number) => (score >= matrix.criticalFrom ? 'critical' : score >= matrix.highFrom ? 'high' : score >= matrix.mediumFrom ? 'medium' : 'low');
	const tone: Record<string, string> = {
		low: 'bg-emerald-500/15 text-emerald-700 dark:text-emerald-300',
		medium: 'bg-amber-500/15 text-amber-700 dark:text-amber-300',
		high: 'bg-orange-500/20 text-orange-700 dark:text-orange-300',
		critical: 'bg-red-500/20 text-red-700 dark:text-red-300'
	};
</script>

<div class="grid gap-4">
	<div class="grid gap-3 sm:grid-cols-3">
		<Label>{t('risk.mediumFrom')}<input type="number" min="2" max="25" class={field} bind:value={matrix.mediumFrom} disabled={readonly} /></Label>
		<Label>{t('risk.highFrom')}<input type="number" min="2" max="25" class={field} bind:value={matrix.highFrom} disabled={readonly} /></Label>
		<Label>{t('risk.criticalFrom')}<input type="number" min="2" max="25" class={field} bind:value={matrix.criticalFrom} disabled={readonly} /></Label>
	</div>

	<!-- The 5 x 5 matrix the bands make, likelihood across and severity down. -->
	<div class="overflow-x-auto">
		<table class="text-center text-xs" aria-label={t('risk.matrix')}>
			<thead><tr><th class="p-1 text-start font-normal text-muted-foreground">{t('risk.severity')} \ {t('risk.likelihood')}</th>{#each [1, 2, 3, 4, 5] as l (l)}<th class="p-1 font-medium">{l}</th>{/each}</tr></thead>
			<tbody>
				{#each [5, 4, 3, 2, 1] as s (s)}
					<tr>
						<th class="p-1 font-medium">{s}</th>
						{#each [1, 2, 3, 4, 5] as l (l)}<td class="p-0.5"><span class="block w-16 rounded px-1 py-1.5 {tone[level(l * s)]}">{t(`risk.level.${level(l * s)}`)}</span></td>{/each}
					</tr>
				{/each}
			</tbody>
		</table>
	</div>

	<div class="grid gap-3">
		{#each matrix.criteria as c, i (c.id)}
			<div class="grid gap-2 rounded-lg border p-3">
				<div class="flex flex-wrap items-end gap-2">
					<Label class="min-w-48 flex-1">{t('risk.name')}<input class={field} maxlength="100" required bind:value={matrix.criteria[i].name} disabled={readonly} /></Label>
					<Label>{t('risk.axis')}
						<select class={field} bind:value={matrix.criteria[i].axis} disabled={readonly}>
							<option value="likelihood">{t('risk.likelihood')}</option>
							<option value="severity">{t('risk.severity')}</option>
						</select>
					</Label>
					<Label>{t('risk.score')}<input type="number" min="1" max="5" class="{field} w-20" bind:value={matrix.criteria[i].score} disabled={readonly} /></Label>
					{#if !readonly}<button type="button" class="mb-2 text-muted-foreground hover:text-destructive" aria-label={t('risk.remove')} onclick={() => remove(i)}><X class="size-4" /></button>{/if}
				</div>
				<ConditionBuilder bind:group={matrix.criteria[i].when} facts={usable} {operators} {locale} {t} {readonly} />
			</div>
		{:else}
			<p class="text-sm text-muted-foreground">{t('risk.none')}</p>
		{/each}
		{#if !readonly}<Button type="button" variant="outline" size="sm" class="justify-self-start" onclick={add}><Plus class="size-4" />{t('risk.add')}</Button>{/if}
	</div>
</div>
