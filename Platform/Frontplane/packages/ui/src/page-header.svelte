<script lang="ts">
	import type { Component, Snippet } from 'svelte';
	import { cn } from './utils.js';

	/** Page title block after AMAN's list pages (ADR-038): icon tile, title, subtitle and actions. */
	let {
		title,
		subtitle,
		icon: Icon,
		actions,
		class: className
	}: { title: string; subtitle?: string; icon?: Component<{ class?: string }>; actions?: Snippet; class?: string } = $props();
</script>

<div class={cn('flex flex-wrap items-center gap-4 animate-enter', className)}>
	{#if Icon}
		<span class="brand-gradient flex size-11 shrink-0 items-center justify-center rounded-xl text-white shadow-lift"><Icon class="size-5" /></span>
	{/if}
	<div class="min-w-0 flex-1">
		<h1 class="truncate text-2xl font-semibold tracking-tight">{title}</h1>
		{#if subtitle}<p class="text-sm text-muted-foreground">{subtitle}</p>{/if}
	</div>
	{#if actions}<div class="flex flex-wrap items-center gap-2">{@render actions()}</div>{/if}
</div>
