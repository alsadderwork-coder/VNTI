<script lang="ts">
	import type { Snippet } from 'svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import { cn } from '@vnti/ui/utils';

	/** Floating glass header of the public pages (ADR-054): brand, the caller's links and actions. */
	let { brand, subtitle, label, class: className, children }: { brand: string; subtitle?: string; label: string; class?: string; children?: Snippet } = $props();
</script>

<header class={cn('glass sticky top-3 z-30 mx-auto flex min-h-15 max-w-7xl items-center justify-between gap-3 rounded-full border px-2.5 py-2 shadow-float sm:px-3', className)}>
	<a href="/" class="flex min-w-0 items-center gap-2.5 ps-1 leading-tight">
		<BrandMark class="size-9" />
		<span class="grid min-w-0">
			<span class="truncate text-[0.9375rem] font-semibold tracking-tight">{brand}</span>
			{#if subtitle}<span class="truncate text-xs text-muted-foreground max-sm:hidden">{subtitle}</span>{/if}
		</span>
	</a>
	<nav class="flex shrink-0 items-center gap-0.5 text-sm" aria-label={label}>{@render children?.()}</nav>
</header>
