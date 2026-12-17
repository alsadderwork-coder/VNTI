<script lang="ts">
	import { ChevronLeft, ChevronRight } from '@lucide/svelte';
	import { cn } from './utils.js';

	/** Numbered pages below a list (ADR-046). Links, so a page has its own address. Phones show fewer numbers. */
	let {
		page,
		pages,
		href,
		summary,
		labels
	}: { page: number; pages: number; href: (page: number) => string; summary?: string; labels: { nav: string; previous: string; next: string } } = $props();

	const numbers = $derived.by(() => {
		const wanted = [1, page - 1, page, page + 1, pages].filter((n) => n >= 1 && n <= pages);
		const unique = [...new Set(wanted)].sort((a, b) => a - b);
		return unique.flatMap((n, i) => (i > 0 && n - unique[i - 1]! > 1 ? [0 - n, n] : [n]));
	});
	const box = 'inline-flex size-9 items-center justify-center rounded-lg border bg-card text-sm transition-colors';
</script>

<div class="flex flex-col items-center justify-between gap-3 text-sm sm:flex-row">
	<p class="text-muted-foreground" aria-live="polite">{summary ?? ''}</p>
	{#if pages > 1}
		<nav aria-label={labels.nav} class="flex flex-wrap items-center gap-1">
			{#if page > 1}
				<a class={cn(box, 'hover:bg-accent')} href={href(page - 1)} rel="prev" aria-label={labels.previous}><ChevronLeft class="size-4 rtl:rotate-180" /></a>
			{:else}
				<span class={cn(box, 'opacity-40')} aria-hidden="true"><ChevronLeft class="size-4 rtl:rotate-180" /></span>
			{/if}
			{#each numbers as n (n)}
				{#if n < 0}
					<span class="px-1 text-muted-foreground" aria-hidden="true">…</span>
				{:else if n === page}
					<span class={cn(box, 'border-primary bg-primary font-medium text-primary-foreground')} aria-current="page">{n}</span>
				{:else}
					<a class={cn(box, 'hover:bg-accent')} href={href(n)}>{n}</a>
				{/if}
			{/each}
			{#if page < pages}
				<a class={cn(box, 'hover:bg-accent')} href={href(page + 1)} rel="next" aria-label={labels.next}><ChevronRight class="size-4 rtl:rotate-180" /></a>
			{:else}
				<span class={cn(box, 'opacity-40')} aria-hidden="true"><ChevronRight class="size-4 rtl:rotate-180" /></span>
			{/if}
		</nav>
	{/if}
</div>
