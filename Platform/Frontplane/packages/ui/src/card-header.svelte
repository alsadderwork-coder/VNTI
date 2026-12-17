<script lang="ts">
	import type { Component, Snippet } from 'svelte';
	import type { HTMLAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	/** Head of a section card: optional tinted icon, the title and description, and actions at the end (ADR-046). */
	let {
		class: className,
		icon: Icon,
		actions,
		children,
		...rest
	}: HTMLAttributes<HTMLDivElement> & { icon?: Component<{ class?: string }>; actions?: Snippet; children?: Snippet } = $props();
</script>

<div data-slot="card-header" class={cn('flex flex-wrap items-start gap-3 px-4 sm:px-5', className)} {...rest}>
	{#if Icon}<span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary" aria-hidden="true"><Icon class="size-4" /></span>{/if}
	<div class="grid min-w-0 flex-1 basis-40 gap-1.5">{@render children?.()}</div>
	{#if actions}<div class="flex flex-wrap items-center gap-2">{@render actions()}</div>{/if}
</div>
