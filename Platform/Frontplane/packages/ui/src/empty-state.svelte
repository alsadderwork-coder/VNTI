<script lang="ts">
	import type { Component, Snippet } from 'svelte';

	let { title, description, icon: Icon, children }: { title: string; description?: string; icon?: Component<{ class?: string }>; children?: Snippet } = $props();
</script>

<div class="grid place-items-center gap-2 rounded-xl border border-dashed bg-card px-6 py-10 text-center animate-fade">
	{#if Icon}<span class="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground"><Icon class="size-6" /></span>{/if}
	<p class="font-medium">{title}</p>
	{#if description}<p class="max-w-sm text-sm text-muted-foreground">{description}</p>{/if}
	{@render children?.()}
</div>
