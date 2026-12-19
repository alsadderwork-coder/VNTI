<script lang="ts">
	import { SvelteFlow, Background, Controls, MiniMap, MarkerType, type NodeTypes, type EdgeTypes, type Connection as FlowConnection } from '@xyflow/svelte';
	import '@xyflow/svelte/dist/style.css';
	import { Plus, Search, X } from '@lucide/svelte';
	import { buttonClass } from '@vnti/ui/button.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { cn } from '@vnti/ui/utils';
	import StepNode, { type StepFlowNode } from './StepNode.svelte';
	import LinkEdge, { type LinkFlowEdge } from './LinkEdge.svelte';
	import StepPanel from './StepPanel.svelte';
	import { icons, type BlockView, type Catalogue, type Connection, type Issue } from './types.js';
	import { addStep, addableTypes, insertOnLink, layout, removeStep, renameStep, summary, targets, type EdgeKind, type Step, type StepType } from '#lib/workflow.js';

	/**
	 * The canvas workflow designer (ADR-038 C1-C3, following AMAN's flow editor): a palette of step types, the
	 * workflow drawn top to bottom with "+" on every link to insert a step there, drag a handle to link two steps,
	 * and the selected step's settings on the right. The node validates; issues come in and are shown per step.
	 */
	let {
		steps = $bindable(),
		catalogue,
		connections = [],
		blocks = [],
		issues = [],
		run = null,
		readonly = false,
		mode = 'product',
		tripEntry = null,
		locale,
		t
	}: {
		steps: Step[];
		catalogue: Catalogue;
		connections?: Connection[];
		blocks?: BlockView[];
		issues?: Issue[];
		/** Steps a run or dry run went through, in order, with what each did. */
		run?: Map<string, { outcome: string; order: number }> | null;
		readonly?: boolean;
		mode?: 'product' | 'block';
		/** ADR-041: the first step of the trip path, marked on the canvas. */
		tripEntry?: string | null;
		locale: 'en' | 'ar';
		t: (key: string, params?: Record<string, string | number>) => string;
	} = $props();

	const nodeTypes: NodeTypes = { step: StepNode };
	const edgeTypes: EdgeTypes = { link: LinkEdge };

	let selected = $state<string | null>(null);
	let picker = $state<{ from: string; kind: EdgeKind; index: number } | { after: string | null } | null>(null);
	let filter = $state('');
	// Where the author dragged a step; otherwise the automatic top-down layout.
	let moved = $state<Record<string, { x: number; y: number }>>({});

	const typeOf = (code: string) => catalogue.stepTypes.find((s) => s.code === code);
	const available = $derived(
		addableTypes(mode)
			.map((code) => typeOf(code))
			.filter((d) => !!d)
			.filter((d) => !filter || d!.name[locale].toLowerCase().includes(filter.toLowerCase()) || d!.code.includes(filter))
	);
	const categories = $derived([...new Set(available.map((d) => d!.category))]);
	const issuesFor = (id: string) => issues.filter((i) => i.stepId === id);
	const general = $derived(issues.filter((i) => !i.stepId || !steps.some((s) => s.id === i.stepId)));

	function title(step: Step) {
		if (step.name) return step.name;
		if (step.type === 'activity' && step.activity) return (catalogue.activities.find((a) => a.code === step.activity) ?? catalogue.countryActivities?.find((a) => a.code === step.activity))?.name[locale] ?? step.id;
		return step.id;
	}

	function label(kind: EdgeKind, text?: string) {
		if (text) return text;
		if (kind === 'else') return t('des.otherwise');
		if (kind === 'then') return t('wf.edge.then');
		if (kind === 'timeout') return t('wf.edge.timeout');
		return undefined;
	}

	let nodes = $state.raw<StepFlowNode[]>([]);
	let edges = $state.raw<LinkFlowEdge[]>([]);

	$effect(() => {
		const auto = layout(steps);
		const travelled = run;
		nodes = auto.nodes.map(({ step, x, y, first }) => {
			const d = typeOf(step.type);
			return {
				id: step.id,
				type: 'step',
				position: moved[step.id] ?? { x: x * 1.55, y: y * 1.5 },
				selected: step.id === selected,
				deletable: false,
				data: {
					step,
					title: title(step),
					typeName: d?.name[locale] ?? step.type,
					summary: step.type === 'activity' ? '' : summary(step),
					icon: d?.icon ?? 'activity',
					tone: d?.tone ?? 'muted',
					first,
					trip: step.id === tripEntry,
					tripLabel: t('des.trip.badge'),
					issues: issuesFor(step.id).length,
					run: travelled?.get(step.id) ?? null,
					dimmed: !!travelled && !travelled.has(step.id)
				}
			};
		});
		const ids = new Set(steps.map((s) => s.id));
		edges = steps.flatMap((s) => {
			const counters: Partial<Record<EdgeKind, number>> = {};
			return targets(s)
				.filter((l) => l.kind !== 'join' && l.to && ids.has(l.to))
				.map((l) => {
					const index = (counters[l.kind] = (counters[l.kind] ?? -1) + 1);
					return {
						id: `${s.id}:${l.kind}:${index}`,
						source: s.id,
						target: l.to!,
						type: 'link',
						deletable: false,
						markerEnd: { type: MarkerType.ArrowClosed, width: 16, height: 16 },
						data: {
							kind: l.kind,
							index,
							label: label(l.kind, l.label),
							travelled: !!travelled && travelled.has(s.id) && travelled.has(l.to!),
							onInsert: readonly || s.type === 'end' ? undefined : (source: string, kind: EdgeKind, i: number) => (picker = { from: source, kind, index: i })
						}
					} satisfies LinkFlowEdge;
				});
		});
	});

	function choose(type: StepType) {
		if (!picker) return;
		const result = 'from' in picker ? insertOnLink(steps, picker.from, picker.kind, picker.index, type) : addStep(steps, type, picker.after);
		steps = result.steps;
		selected = result.id;
		picker = null;
		filter = '';
	}

	function connect(c: FlowConnection) {
		if (readonly || c.source === c.target) return;
		steps = steps.map((s) => {
			if (s.id !== c.source) return s;
			if (s.type === 'branch') return s.cases?.length ? { ...s, else: c.target } : { ...s, else: c.target };
			if (s.type === 'parallel') return { ...s, branches: [...new Set([...(s.branches ?? []), c.target])] };
			if (s.type === 'end') return s;
			return { ...s, next: c.target };
		});
	}

	const selectedIndex = $derived(steps.findIndex((s) => s.id === selected));
</script>

<!-- Below lg the canvas and the step settings stack and the page scrolls; steps are added from a button. -->
<div class="grid grid-cols-1 overflow-hidden rounded-xl border bg-card lg:h-full lg:min-h-[34rem] lg:grid-cols-[13rem_minmax(0,1fr)_21rem]">
	<!-- Palette -->
	<aside class="hidden min-h-0 overflow-y-auto border-e bg-muted/30 p-3 lg:block">
		<div class="mb-2 text-xs font-semibold tracking-wide text-muted-foreground uppercase">{t('des.palette')}</div>
		{#if readonly}
			<p class="text-xs text-muted-foreground">{t('des.readonly')}</p>
		{:else}
			<div class="grid gap-3">
				{#each [...new Set(addableTypes(mode).map((c) => typeOf(c)?.category).filter(Boolean))] as category (category)}
					<div class="grid gap-1">
						<div class="text-[11px] font-medium text-muted-foreground">{t(`des.category.${category}`)}</div>
						{#each addableTypes(mode).filter((c) => typeOf(c)?.category === category) as code (code)}
							{@const d = typeOf(code)!}
							{@const Icon = icons[d.icon] ?? icons.activity}
							<button
								type="button"
								class="flex items-center gap-2 rounded-lg px-2 py-1.5 text-start text-sm transition hover:bg-background hover:shadow-soft"
								title={d.description[locale]}
								onclick={() => {
									const r = addStep(steps, code, selected);
									steps = r.steps;
									selected = r.id;
								}}>
								<Icon class="size-4 text-muted-foreground" />{d.name[locale]}
							</button>
						{/each}
					</div>
				{/each}
				<p class="text-[11px] text-muted-foreground">{t('des.paletteHelp')}</p>
			</div>
		{/if}
	</aside>

	<!-- Canvas -->
	<div class="relative h-[60dvh] min-h-[22rem] lg:h-auto lg:min-h-0">
		{#if !readonly && steps.length}
			<button type="button" class="{buttonClass('outline', 'sm')} absolute start-3 top-3 z-10 shadow-soft lg:hidden" onclick={() => (picker = { after: selected })}><Plus />{t('wf.add')}</button>
		{/if}
		{#if steps.length === 0}
			<div class="absolute inset-0 z-10 flex items-center justify-center p-6">
				<EmptyState title={t('wf.empty')}>
					{#if !readonly}<button type="button" class="text-sm font-medium text-primary hover:underline" onclick={() => (picker = { after: null })}>{t('wf.add')}</button>{/if}
				</EmptyState>
			</div>
		{/if}
		<SvelteFlow
			bind:nodes
			bind:edges
			{nodeTypes}
			{edgeTypes}
			fitView
			fitViewOptions={{ padding: 0.2, maxZoom: 1 }}
			minZoom={0.25}
			maxZoom={1.6}
			nodesConnectable={!readonly}
			deleteKey={null}
			proOptions={{ hideAttribution: true }}
			onnodeclick={({ node }) => (selected = node.id)}
			onpaneclick={() => (selected = null)}
			onnodedragstop={({ targetNode }) => targetNode && (moved = { ...moved, [targetNode.id]: targetNode.position })}
			onconnect={connect}>
			<Background gap={18} />
			<Controls showLock={false} />
			<MiniMap pannable zoomable class="hidden md:block" />
		</SvelteFlow>
		{#if general.length}
			<div class="absolute start-3 bottom-3 z-10 max-w-md rounded-lg border border-destructive/40 bg-card/95 p-2 text-xs text-destructive shadow-soft backdrop-blur">
				{#each general as g (g.message)}<div>{g.message}</div>{/each}
			</div>
		{/if}
	</div>

	<!-- Settings of the selected step -->
	<aside class="min-h-0 border-t p-4 lg:overflow-y-auto lg:border-s lg:border-t-0">
		{#if selectedIndex >= 0}
			{#key selected}
				<StepPanel
					bind:step={steps[selectedIndex]}
					{steps}
					{catalogue}
					{connections}
					{blocks}
					issues={issuesFor(selected!)}
					{locale}
					{t}
					{readonly}
					onrename={(from, to) => {
						steps = renameStep(steps, from, to);
						if (moved[from]) moved = { ...moved, [to]: moved[from] };
						selected = to;
					}}
					onremove={() => {
						steps = removeStep(steps, selected!);
						selected = null;
					}} />
			{/key}
		{:else}
			<div class="grid gap-2 text-sm text-muted-foreground">
				<p>{t('wf.select')}</p>
				<p class="text-xs">{t('des.insertHelp')}</p>
			</div>
		{/if}
	</aside>
</div>

<Dialog bind:open={() => picker !== null, (v) => !v && (picker = null)} title={t('des.pickStep')}>
	<div class="grid gap-3">
		<label class="flex min-w-0 items-center gap-2 rounded-lg border px-3">
			<Search class="size-4 text-muted-foreground" />
			<input class="h-10 min-w-0 flex-1 bg-transparent text-base outline-none md:h-9 md:text-sm" placeholder={t('des.searchSteps')} bind:value={filter} />
			{#if filter}<button type="button" aria-label="x" onclick={() => (filter = '')}><X class="size-3.5" /></button>{/if}
		</label>
		{#each categories as category (category)}
			<div class="grid gap-1.5">
				<div class="text-xs font-medium text-muted-foreground">{t(`des.category.${category}`)}</div>
				<div class="grid gap-1.5 sm:grid-cols-2">
					{#each available.filter((d) => d!.category === category) as d (d!.code)}
						{@const Icon = icons[d!.icon] ?? icons.activity}
						<button type="button" class={cn('flex items-start gap-2.5 rounded-lg border p-2.5 text-start transition-colors hover:border-primary/50 hover:bg-primary/5')} onclick={() => choose(d!.code as StepType)}>
							<span class="flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Icon class="size-4" /></span>
							<span class="grid">
								<span class="text-sm font-medium">{d!.name[locale]}</span>
								<span class="text-xs text-muted-foreground">{d!.description[locale]}</span>
							</span>
						</button>
					{/each}
				</div>
			</div>
		{/each}
	</div>
</Dialog>
