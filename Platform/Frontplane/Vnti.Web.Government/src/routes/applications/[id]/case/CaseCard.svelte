<!-- ADR-090: one card of the case page. As tall as what it shows (ADR-097). `id` is where the links of the points to review go. -->
<script lang="ts">
	import type { Component, Snippet } from 'svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';

	let { id, icon, title, description, fill = false, class: className, children }: { /** As tall as the place it is given. */ fill?: boolean; id?: string; icon: Component<{ class?: string }>; title: string; description?: string; class?: string; children: Snippet } = $props();
	const heading = $props.id();
</script>

<section {id} aria-labelledby={heading} class={['min-w-0 scroll-mt-20', fill && 'flex flex-col', className]}>
	<Card class={['max-h-full gap-3 py-4 sm:py-4', fill && 'flex-1']}>
		<CardHeader {icon}>
			<h2 id={heading} class="text-base leading-snug font-semibold tracking-tight">{title}</h2>
			{#if description}<p class="text-xs text-muted-foreground">{description}</p>{/if}
		</CardHeader>
		<div class={['flex min-h-0 min-w-0 flex-col gap-3 px-4', fill && 'flex-1']}>{@render children()}</div>
	</Card>
</section>
