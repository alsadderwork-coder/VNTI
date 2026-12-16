<script lang="ts" module>
	import type { Edge } from '@xyflow/svelte';
	import type { EdgeKind } from '#lib/workflow.js';

	export type LinkEdgeData = {
		kind: EdgeKind;
		index: number;
		label?: string;
		/** Shown as "+" in the middle of the link when the workflow can be edited. */
		onInsert?: (source: string, kind: EdgeKind, index: number) => void;
		travelled?: boolean;
	};
	export type LinkFlowEdge = Edge<LinkEdgeData, 'link'>;
</script>

<script lang="ts">
	import { BaseEdge, EdgeLabel, getSmoothStepPath, type EdgeProps } from '@xyflow/svelte';
	import { Plus } from '@lucide/svelte';
	import { cn } from '@vnti/ui/utils';

	let { id, source, sourceX, sourceY, targetX, targetY, sourcePosition, targetPosition, markerEnd, data }: EdgeProps<LinkFlowEdge> = $props();
	const geometry = $derived(getSmoothStepPath({ sourceX, sourceY, targetX, targetY, sourcePosition, targetPosition, borderRadius: 14 }));
	const kind = $derived(data?.kind ?? 'next');
	const stroke = $derived(
		data?.travelled ? 'stroke-primary' : kind === 'else' ? 'stroke-muted-foreground/60' : kind === 'timeout' ? 'stroke-amber-500/70' : kind === 'case' || kind === 'then' ? 'stroke-emerald-500/70' : 'stroke-muted-foreground/70'
	);
</script>

<BaseEdge {id} path={geometry[0]} {markerEnd} class={cn('!stroke-[1.5]', stroke, data?.travelled && 'flow-dash !stroke-2', kind === 'else' && '[stroke-dasharray:5_4]')} />
<EdgeLabel x={geometry[1]} y={geometry[2]} class="nodrag nopan flex items-center gap-1">
	{#if data?.label}
		<span class="max-w-32 truncate rounded-md border bg-card px-1.5 py-0.5 text-[10px] font-medium text-muted-foreground shadow-soft">{data.label}</span>
	{/if}
	{#if data?.onInsert}
		<button
			type="button"
			class="flex size-5 items-center justify-center rounded-full border bg-card text-muted-foreground opacity-70 shadow-soft transition hover:scale-110 hover:border-primary hover:text-primary hover:opacity-100"
			aria-label="+"
			onclick={() => data.onInsert?.(source, kind, data.index)}><Plus class="size-3" /></button>
	{/if}
</EdgeLabel>
