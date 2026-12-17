<script lang="ts">
	import type { Component, Snippet } from 'svelte';
	import { ArrowLeft } from '@lucide/svelte';
	import { cn } from './utils.js';

	/**
	 * Title block of every page (ADR-046, ADR-048): the navy panel with icon, title, one line of description and the page's actions.
	 * On phones the actions move under the title. `title` may hold a reference number: it wraps, never cuts off.
	 */
	let {
		title,
		subtitle,
		icon: Icon,
		backHref,
		backLabel,
		mono = false,
		badges,
		actions,
		class: className
	}: {
		title: string;
		subtitle?: string;
		icon?: Component<{ class?: string }>;
		backHref?: string;
		backLabel?: string;
		mono?: boolean;
		badges?: Snippet;
		actions?: Snippet;
		class?: string;
	} = $props();
</script>

<div class={cn('brand-panel flex flex-col gap-4 rounded-panel px-5 py-5 sm:flex-row sm:flex-wrap sm:items-center sm:px-7 sm:py-6 print:hidden', className)}>
	<div class="flex min-w-0 flex-1 items-start gap-3 sm:min-w-80 sm:items-center sm:gap-4">
		{#if backHref}
			<a href={backHref} aria-label={backLabel} title={backLabel} class="mt-1 inline-flex size-9 shrink-0 items-center justify-center rounded-lg border bg-card text-muted-foreground transition-colors hover:bg-accent hover:text-foreground sm:mt-0"><ArrowLeft class="size-4 rtl:rotate-180" /></a>
		{/if}
		{#if Icon}
			<span class="flex size-11 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary" aria-hidden="true"><Icon class="size-5" /></span>
		{/if}
		<div class="min-w-0 flex-1">
			<div class="flex flex-wrap items-center gap-x-3 gap-y-1">
				<h1 class={cn('min-w-0 text-2xl leading-tight font-medium tracking-tight break-words sm:text-[2rem]', mono && 'font-mono text-xl sm:text-2xl')}><bdi>{title}</bdi></h1>
				{@render badges?.()}
			</div>
			{#if subtitle}<p class="mt-2 max-w-[60em] text-sm text-pretty text-muted-foreground">{subtitle}</p>{/if}
		</div>
	</div>
	{#if actions}<div class="flex flex-wrap items-center gap-2">{@render actions()}</div>{/if}
</div>
