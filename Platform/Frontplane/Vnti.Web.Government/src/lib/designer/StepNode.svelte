<script lang="ts" module>
	import type { Node } from '@xyflow/svelte';
	import type { Step } from '#lib/workflow.js';

	export type StepNodeData = {
		step: Step;
		title: string;
		typeName: string;
		summary: string;
		icon: string;
		tone: string;
		first: boolean;
		/** ADR-041: this step is where a declared trip reopens the run. */
		trip?: boolean;
		tripLabel?: string;
		/** ADR-092: the checks run again from here. */
		firstCheck?: boolean;
		firstCheckLabel?: string;
		issues: number;
		/** Dry run or recorded run: what the step did, shown as a badge; dimmed when the run never got here. */
		run?: { outcome: string; order: number } | null;
		dimmed?: boolean;
	};
	export type StepFlowNode = Node<StepNodeData, 'step'>;
</script>

<script lang="ts">
	import { Handle, Position, type NodeProps } from '@xyflow/svelte';
	import { cn } from '@vnti/ui/utils';
	import { icons, tones } from './types.js';

	let { data, selected }: NodeProps<StepFlowNode> = $props();
	const Icon = $derived(icons[data.icon] ?? icons.activity);
	const tone = $derived(tones[data.tone] ?? tones.muted);
	const end = $derived(data.step.type === 'end');
</script>

<div
	class={cn(
		'group relative w-60 rounded-xl border bg-card px-3 py-2.5 text-card-foreground shadow-soft transition-[border-color,opacity] duration-200 hover:border-primary/50',
		selected && `ring-2 ${tone.ring}`,
		data.issues > 0 && 'border-destructive/60',
		data.dimmed && 'opacity-40',
		end && 'w-40 rounded-full py-2'
	)}>
	{#if !data.first && !data.trip}<Handle type="target" position={Position.Top} class="!size-2 !border-0 !bg-muted-foreground/50" />{/if}
	<div class="flex items-center gap-2.5">
		<span class={cn('flex size-8 shrink-0 items-center justify-center rounded-lg', tone.bubble)}><Icon class="size-4" /></span>
		<div class="min-w-0 flex-1">
			<div class="flex items-center gap-1.5">
				<span class="truncate text-sm font-medium">{data.title}</span>
				{#if data.first}<span class="size-1.5 shrink-0 rounded-full bg-primary" aria-hidden="true"></span>{/if}
			</div>
			<div class="truncate text-[11px] text-muted-foreground">{data.typeName}{data.summary ? ` · ${data.summary}` : ''}</div>
		</div>
		{#if data.issues > 0}
			<span class="rounded-full bg-destructive px-1.5 text-[10px] font-semibold text-white">{data.issues}</span>
		{/if}
	</div>
	{#if data.trip}
		<span class="absolute -top-2.5 start-2 rounded-full bg-primary px-2 py-0.5 text-[10px] font-medium text-primary-foreground shadow-soft">{data.tripLabel}</span>
	{/if}
	{#if data.firstCheck}
		<span class="absolute -top-2.5 end-2 rounded-full border bg-card px-2 py-0.5 text-[10px] font-medium shadow-soft">{data.firstCheckLabel}</span>
	{/if}
	{#if data.run}
		<span class="absolute -top-2.5 end-2 rounded-full bg-foreground px-2 py-0.5 text-[10px] font-medium text-background shadow-soft animate-pop">{data.run.order}. {data.run.outcome}</span>
	{/if}
	{#if !end}<Handle type="source" position={Position.Bottom} class="!size-2 !border-0 !bg-muted-foreground/50" />{/if}
</div>
