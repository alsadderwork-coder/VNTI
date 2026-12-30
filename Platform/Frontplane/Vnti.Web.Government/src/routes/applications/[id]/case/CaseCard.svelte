<!-- ADR-090: one card of the case page. `id` is where the attention banner's links go. -->
<script lang="ts">
	import type { Component, Snippet } from 'svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';

	let { id, icon, title, description, class: className, children }: { id?: string; icon: Component<{ class?: string }>; title: string; description?: string; class?: string; children: Snippet } = $props();
	const heading = $props.id();
</script>

<section {id} aria-labelledby={heading} class={['flex min-w-0 scroll-mt-20', className]}>
	<Card class="w-full gap-3 py-4 sm:py-4">
		<CardHeader {icon}>
			<h2 id={heading} class="text-base leading-snug font-semibold tracking-tight">{title}</h2>
			{#if description}<p class="text-xs text-muted-foreground">{description}</p>{/if}
		</CardHeader>
		<div class="flex min-w-0 flex-1 flex-col gap-3 px-4">{@render children()}</div>
	</Card>
</section>
