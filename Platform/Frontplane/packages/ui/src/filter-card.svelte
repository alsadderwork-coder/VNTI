<script lang="ts">
	import type { Snippet } from 'svelte';
	import { Search } from '@lucide/svelte';
	import Button from './button.svelte';
	import { cn } from './utils.js';

	/**
	 * Filters above a list (ADR-046): labelled fields in one, two or four columns, then the buttons. A plain GET
	 * form, so a filtered list has its own address and works without scripts.
	 */
	let {
		submitLabel,
		resetLabel,
		resetHref,
		action,
		class: className,
		children,
		actions
	}: { submitLabel: string; resetLabel?: string; resetHref?: string; action?: string; class?: string; children: Snippet; actions?: Snippet } = $props();
</script>

<form method="GET" {action} class={cn('grid gap-3 rounded-xl border bg-card p-3 shadow-soft sm:px-4', className)}>
	<div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4">{@render children()}</div>
	<div class="flex flex-col gap-2 sm:flex-row sm:flex-wrap sm:justify-end">
		{@render actions?.()}
		{#if resetHref}<Button variant="outline" href={resetHref}>{resetLabel}</Button>{/if}
		<Button type="submit"><Search />{submitLabel}</Button>
	</div>
</form>
