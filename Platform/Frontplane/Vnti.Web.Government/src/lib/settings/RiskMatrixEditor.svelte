<script lang="ts" module>
	import type { ConditionGroup } from '#lib/workflow.js';

	export type RiskLevel = 'low' | 'medium' | 'high' | 'critical';
	export type RiskAxis = 'likelihood' | 'severity' | 'cell';
	export type RiskCriterion = {
		id: string;
		name: string;
		axis: RiskAxis;
		score: number;
		likelihood?: number | null;
		severity?: number | null;
		category?: string | null;
		message?: string | null;
		messageAr?: string | null;
		when: ConditionGroup;
	};
	export type RiskMatrix = {
		criteria: RiskCriterion[];
		mediumFrom: number;
		highFrom: number;
		criticalFrom: number;
		size?: number;
		likelihoodLabels?: string[] | null;
		severityLabels?: string[] | null;
		cells?: RiskLevel[] | null;
		method?: 'axes' | 'worstCell' | null;
	};

	export const levels: RiskLevel[] = ['low', 'medium', 'high', 'critical'];

	export const emptyRisk = (): RiskMatrix => ({ criteria: [], mediumFrom: 5, highFrom: 10, criticalFrom: 17, size: 5, likelihoodLabels: null, severityLabels: null, cells: null, method: 'axes' });

	/** Fills the fields a matrix saved before ADR-055 does not have. */
	export const normaliseRisk = (src: Partial<RiskMatrix> | null | undefined): RiskMatrix => ({
		...emptyRisk(),
		...(src ?? {}),
		criteria: src?.criteria ?? [],
		size: src?.size ?? 5,
		method: src?.method ?? 'axes'
	});

	export const bandLevel = (m: RiskMatrix, score: number): RiskLevel => (score >= m.criticalFrom ? 'critical' : score >= m.highFrom ? 'high' : score >= m.mediumFrom ? 'medium' : 'low');

	/** ADR-055: the painted level of a cell when the country painted them, else the level the bands give. */
	export function levelAt(m: RiskMatrix, l: number, s: number): RiskLevel {
		const n = m.size ?? 5;
		return m.cells && m.cells.length === n * n ? m.cells[(l - 1) * n + (s - 1)] : bandLevel(m, l * s);
	}

	/** Cell colours, one tone per level; the text says the level, so colour is never the only signal. */
	export const tone: Record<RiskLevel, string> = {
		low: 'bg-emerald-500/15 text-emerald-800 ring-emerald-600/25 dark:text-emerald-200',
		medium: 'bg-amber-400/20 text-amber-800 ring-amber-600/25 dark:text-amber-200',
		high: 'bg-orange-500/25 text-orange-800 ring-orange-600/30 dark:text-orange-200',
		critical: 'bg-red-500/25 text-red-800 ring-red-600/35 dark:text-red-200'
	};
</script>

<script lang="ts">
	import { inputClass } from '@vnti/ui/input.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Label from '@vnti/ui/label.svelte';
	import { Crosshair, Paintbrush, Plus, RotateCcw, X } from '@lucide/svelte';
	import ConditionBuilder from '#lib/designer/ConditionBuilder.svelte';
	import type { FactDescriptor } from '#lib/designer/types.js';

	/**
	 * ADR-049 decision 5 and ADR-055: the country's risk matrix builder, after AMAN's. A 3 to 5 cell grid of likelihood by
	 * severity with named steps; each cell has a level, from the bands or painted by hand (click a cell in paint mode). Each
	 * criterion is a condition over the case's facts that either scores one axis or is placed on a cell (click a cell in
	 * place mode). The method says how matched criteria combine: per axis, or the worst single criterion as in AMAN.
	 */
	let {
		matrix = $bindable(),
		facts,
		operators,
		locale,
		t,
		readonly = false,
		highlight = null
	}: {
		matrix: RiskMatrix;
		facts: FactDescriptor[];
		operators: Record<string, string[]>;
		locale: 'en' | 'ar';
		t: (key: string, params?: Record<string, string | number>) => string;
		readonly?: boolean;
		/** A cell to ring, for example the result of a test run. */
		highlight?: { likelihood: number; severity: number } | null;
	} = $props();

	const field = inputClass;
	const usable = $derived(facts.filter((f) => !f.field.startsWith('http.') && !f.field.startsWith('risk.')));
	const n = $derived(matrix.size ?? 5);
	const steps = $derived(Array.from({ length: n }, (_, i) => i + 1));
	const painted = $derived(!!matrix.cells && matrix.cells.length === n * n);

	/** paint: a click cycles the cell's level; place: a click puts the chosen criterion on the cell. */
	let mode = $state<'paint' | 'place'>('paint');
	let placing = $state<number | null>(null);

	const defaultLabel = (axis: 'likelihood' | 'severity', i: number) => t(`risk.${axis}.${n}.${i}`);
	const label = (axis: 'likelihood' | 'severity', i: number) => (axis === 'likelihood' ? matrix.likelihoodLabels : matrix.severityLabels)?.[i - 1] || defaultLabel(axis, i);

	function setSize(size: number) {
		if (readonly || size === n) return;
		const top = size * size;
		const clamp = (v: number | null | undefined) => Math.min(Math.max(v ?? 1, 1), size);
		matrix = {
			...matrix,
			size,
			cells: null,
			likelihoodLabels: null,
			severityLabels: null,
			// Bands keep their share of the new top score, so the picture stays alike.
			mediumFrom: Math.max(2, Math.round((matrix.mediumFrom / (n * n)) * top)),
			highFrom: Math.max(3, Math.round((matrix.highFrom / (n * n)) * top)),
			criticalFrom: Math.min(top, Math.max(4, Math.round((matrix.criticalFrom / (n * n)) * top))),
			criteria: matrix.criteria.map((c) => ({ ...c, score: clamp(c.score), likelihood: c.axis === 'cell' ? clamp(c.likelihood) : c.likelihood, severity: c.axis === 'cell' ? clamp(c.severity) : c.severity }))
		};
	}

	function click(l: number, s: number) {
		if (readonly) return;
		if (mode === 'place') {
			// Without a chosen criterion a click in place mode does nothing, so no cell is repainted by mistake.
			if (placing === null || !matrix.criteria[placing]) return;
			const criteria = [...matrix.criteria];
			criteria[placing] = { ...criteria[placing], axis: 'cell', likelihood: l, severity: s };
			matrix = { ...matrix, criteria };
			return;
		}
		const cells = painted ? [...(matrix.cells as RiskLevel[])] : steps.flatMap((li) => steps.map((si) => bandLevel(matrix, li * si)));
		const i = (l - 1) * n + (s - 1);
		cells[i] = levels[(levels.indexOf(cells[i]) + 1) % levels.length];
		matrix = { ...matrix, cells };
	}

	const resetCells = () => (matrix = { ...matrix, cells: null });

	function setLabel(axis: 'likelihood' | 'severity', i: number, value: string) {
		const key = axis === 'likelihood' ? 'likelihoodLabels' : 'severityLabels';
		const current = matrix[key] ?? steps.map((step) => defaultLabel(axis, step));
		const next = [...current];
		next[i - 1] = value;
		matrix = { ...matrix, [key]: next };
	}

	function add() {
		const next = matrix.criteria.length + 1;
		matrix = { ...matrix, criteria: [...matrix.criteria, { id: `r${Date.now().toString(36)}${next}`, name: '', axis: 'cell', score: 1, likelihood: Math.min(3, n), severity: Math.min(3, n), when: { combine: 'and', rules: [] } }] };
		placing = matrix.criteria.length - 1;
		mode = 'place';
	}
	function remove(i: number) {
		matrix = { ...matrix, criteria: matrix.criteria.filter((_, j) => j !== i) };
		placing = null;
	}

	const onCell = (l: number, s: number) => matrix.criteria.filter((c) => c.axis === 'cell' && c.likelihood === l && c.severity === s);
	const counts = $derived(Object.fromEntries(levels.map((lv) => [lv, steps.flatMap((l) => steps.map((s) => levelAt(matrix, l, s))).filter((x) => x === lv).length])));
</script>

<div class="grid gap-4">
	<!-- Shape: size, method, bands. -->
	<div class="grid gap-3 md:grid-cols-[auto_1fr] md:items-end">
		<div class="grid gap-1.5">
			<span class="text-sm font-medium">{t('risk.size')}</span>
			<div class="inline-flex rounded-lg border bg-muted/40 p-0.5" role="radiogroup" aria-label={t('risk.size')}>
				{#each [3, 4, 5] as size (size)}
					<button type="button" role="radio" aria-checked={n === size} disabled={readonly} class="rounded-md px-3 py-1.5 text-sm transition {n === size ? 'bg-background font-semibold shadow-sm' : 'text-muted-foreground hover:text-foreground'}" onclick={() => setSize(size)}>{size} × {size}</button>
				{/each}
			</div>
		</div>
		<Label>{t('risk.method')}
			<select class={field} bind:value={matrix.method} disabled={readonly}>
				<option value="axes">{t('risk.method.axes')}</option>
				<option value="worstCell">{t('risk.method.worstCell')}</option>
			</select>
		</Label>
	</div>
	<div class="grid gap-3 sm:grid-cols-3">
		<Label>{t('risk.mediumFrom')}<input type="number" min="2" max={n * n} class={field} bind:value={matrix.mediumFrom} disabled={readonly} /></Label>
		<Label>{t('risk.highFrom')}<input type="number" min="2" max={n * n} class={field} bind:value={matrix.highFrom} disabled={readonly} /></Label>
		<Label>{t('risk.criticalFrom')}<input type="number" min="2" max={n * n} class={field} bind:value={matrix.criticalFrom} disabled={readonly} /></Label>
	</div>

	<!-- The heat grid: likelihood up the side (most likely on top), severity along the bottom. -->
	<div class="grid gap-3 rounded-xl border bg-card/60 p-4">
		<div class="flex flex-wrap items-center gap-2">
			{#if !readonly}
				<div class="inline-flex rounded-lg border bg-muted/40 p-0.5">
					<button type="button" class="inline-flex items-center gap-1.5 rounded-md px-2.5 py-1 text-xs transition {mode === 'paint' ? 'bg-background font-semibold shadow-sm' : 'text-muted-foreground'}" onclick={() => (mode = 'paint')}><Paintbrush class="size-3.5" />{t('risk.mode.paint')}</button>
					<button type="button" class="inline-flex items-center gap-1.5 rounded-md px-2.5 py-1 text-xs transition {mode === 'place' ? 'bg-background font-semibold shadow-sm' : 'text-muted-foreground'}" onclick={() => (mode = 'place')}><Crosshair class="size-3.5" />{t('risk.mode.place')}</button>
				</div>
				<p class="text-xs text-muted-foreground">{mode === 'paint' ? t('risk.mode.paintHelp') : placing === null ? t('risk.mode.placePick') : t('risk.mode.placeHelp', { name: matrix.criteria[placing]?.name || t('risk.unnamed') })}</p>
				{#if painted}<Button type="button" variant="ghost" size="sm" class="ms-auto" onclick={resetCells}><RotateCcw class="size-3.5" />{t('risk.resetCells')}</Button>{/if}
			{/if}
		</div>

		<div class="overflow-x-auto">
			<div class="grid w-max gap-1" style="grid-template-columns: auto repeat({n}, minmax(5.5rem, 1fr));" role="grid" aria-label={t('risk.matrix')}>
				{#each [...steps].reverse() as l (l)}
					<div class="flex items-center justify-end pe-2 text-end text-xs" role="rowheader">
						<span><span class="font-semibold">{l}</span> <span class="text-muted-foreground">{label('likelihood', l)}</span></span>
					</div>
					{#each steps as s (s)}
						{@const lv = levelAt(matrix, l, s)}
						{@const here = onCell(l, s)}
						{@const hit = highlight && highlight.likelihood === l && highlight.severity === s}
						<button
							type="button"
							role="gridcell"
							disabled={readonly}
							title="{t('risk.likelihood')} {l} × {t('risk.severity')} {s} = {l * s}"
							class="group relative flex h-16 flex-col items-start justify-between rounded-lg p-2 text-start ring-1 ring-inset transition {tone[lv]} {readonly ? '' : 'hover:-translate-y-0.5 hover:shadow-md'} {hit ? 'outline-2 outline-offset-2 outline-foreground' : ''}"
							onclick={() => click(l, s)}
						>
							<span class="text-[11px] font-semibold tracking-wide uppercase">{t(`risk.level.${lv}`)}</span>
							<span class="flex w-full items-end justify-between text-[11px] opacity-80">
								<span>{l * s}</span>
								{#if here.length}<span class="rounded-full bg-background/70 px-1.5 font-semibold text-foreground">{here.length}</span>{/if}
							</span>
						</button>
					{/each}
				{/each}
				<div></div>
				{#each steps as s (s)}
					<div class="pt-1 text-center text-xs" role="columnheader"><span class="font-semibold">{s}</span> <span class="text-muted-foreground">{label('severity', s)}</span></div>
				{/each}
			</div>
		</div>
		<div class="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
			<span>↑ {t('risk.likelihood')} · {t('risk.severity')} →</span>
			<span class="flex flex-wrap gap-1.5">
				{#each levels as lv (lv)}<span class="rounded-md px-2 py-0.5 ring-1 ring-inset {tone[lv]}">{t(`risk.level.${lv}`)} {counts[lv]}</span>{/each}
			</span>
		</div>
	</div>

	<!-- Step names, AMAN's likelihood and severity labels. -->
	<details class="rounded-xl border p-3">
		<summary class="cursor-pointer text-sm font-medium">{t('risk.labels')}</summary>
		<div class="mt-3 grid gap-4 md:grid-cols-2">
			{#each ['likelihood', 'severity'] as const as axis (axis)}
				<div class="grid gap-2">
					<span class="text-xs font-semibold text-muted-foreground uppercase">{t(`risk.${axis}`)}</span>
					{#each steps as i (i)}
						<label class="flex items-center gap-2 text-sm"><span class="w-4 font-semibold">{i}</span><input class={field} maxlength="40" value={label(axis, i)} disabled={readonly} oninput={(e) => setLabel(axis, i, e.currentTarget.value)} /></label>
					{/each}
				</div>
			{/each}
		</div>
	</details>

	<!-- Criteria: a condition and where it lands. -->
	<div class="grid gap-3">
		{#each matrix.criteria as c, i (c.id)}
			{@const cellLevel = c.axis === 'cell' ? levelAt(matrix, c.likelihood ?? 1, c.severity ?? 1) : null}
			<div class="grid gap-3 rounded-xl border p-3 transition {placing === i && mode === 'place' ? 'border-primary ring-2 ring-primary/20' : ''}">
				<div class="flex flex-wrap items-end gap-2">
					<Label class="min-w-48 flex-1">{t('risk.name')}<input class={field} maxlength="120" required bind:value={matrix.criteria[i].name} disabled={readonly} /></Label>
					<Label class="w-36">{t('risk.category')}<input class={field} maxlength="40" bind:value={matrix.criteria[i].category} disabled={readonly} /></Label>
					<Label>{t('risk.axis')}
						<select class={field} bind:value={matrix.criteria[i].axis} disabled={readonly}>
							<option value="cell">{t('risk.axis.cell')}</option>
							<option value="likelihood">{t('risk.likelihood')}</option>
							<option value="severity">{t('risk.severity')}</option>
						</select>
					</Label>
					{#if c.axis === 'cell'}
						<Label>{t('risk.likelihood')}<select class="{field} w-20" bind:value={matrix.criteria[i].likelihood} disabled={readonly}>{#each steps as v (v)}<option value={v}>{v}</option>{/each}</select></Label>
						<Label>{t('risk.severity')}<select class="{field} w-20" bind:value={matrix.criteria[i].severity} disabled={readonly}>{#each steps as v (v)}<option value={v}>{v}</option>{/each}</select></Label>
						{#if cellLevel}<span class="mb-2 rounded-md px-2 py-1 text-xs font-semibold ring-1 ring-inset {tone[cellLevel]}">{t(`risk.level.${cellLevel}`)}</span>{/if}
						{#if !readonly}<Button type="button" variant={placing === i && mode === 'place' ? 'default' : 'outline'} size="sm" class="mb-0.5" onclick={() => { placing = i; mode = 'place'; }}><Crosshair class="size-3.5" />{t('risk.placeOnGrid')}</Button>{/if}
					{:else}
						<Label>{t('risk.scoreOf', { max: n })}<input type="number" min="1" max={n} class="{field} w-20" bind:value={matrix.criteria[i].score} disabled={readonly} /></Label>
					{/if}
					{#if !readonly}<button type="button" class="mb-2 text-muted-foreground hover:text-destructive" aria-label={t('risk.remove')} onclick={() => remove(i)}><X class="size-4" /></button>{/if}
				</div>
				<div class="grid gap-2 md:grid-cols-2">
					<Label>{t('risk.message')}<input class={field} maxlength="300" bind:value={matrix.criteria[i].message} disabled={readonly} /></Label>
					<Label>{t('risk.messageAr')}<input class={field} dir="rtl" maxlength="300" bind:value={matrix.criteria[i].messageAr} disabled={readonly} /></Label>
				</div>
				<ConditionBuilder bind:group={matrix.criteria[i].when} facts={usable} {operators} {locale} {t} {readonly} />
			</div>
		{:else}
			<p class="text-sm text-muted-foreground">{t('risk.none')}</p>
		{/each}
		{#if !readonly}<Button type="button" variant="outline" size="sm" class="justify-self-start" onclick={add}><Plus class="size-4" />{t('risk.add')}</Button>{/if}
	</div>
</div>
