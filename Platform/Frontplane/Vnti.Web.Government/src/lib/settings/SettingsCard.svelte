<script lang="ts">
	import type { Component, Snippet } from 'svelte';
	import Card from '@vnti/ui/card.svelte';

	let { icon: Icon, title, help, class: className, children }: { icon: Component<{ class?: string }>; title: string; help?: string; class?: string; children: Snippet } = $props();
</script>

<Card class={['content-start gap-4 p-4 sm:p-4', className]}>
	<div class="flex items-center gap-3">
		<span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Icon class="size-4" /></span>
		<div class="min-w-0"><h2 class="font-semibold">{title}</h2>{#if help}<p class="text-sm text-muted-foreground">{help}</p>{/if}</div>
	</div>
	{@render children()}
</Card>
