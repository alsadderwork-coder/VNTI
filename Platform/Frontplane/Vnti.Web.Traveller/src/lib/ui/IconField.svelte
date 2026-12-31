<script lang="ts">
	import type { Component, Snippet } from 'svelte';

	/** A text field with a small picture before the text, on the signed-out forms (ADR-096). Give the field `ps-10`. */
	let { icon: Icon, children }: { icon: Component<{ class?: string }>; children: Snippet } = $props();
</script>

<span class="relative block">
	{@render children()}
	<Icon class="pointer-events-none absolute start-3 top-3 z-[1] size-4 text-muted-foreground md:top-2.5" />
</span>
