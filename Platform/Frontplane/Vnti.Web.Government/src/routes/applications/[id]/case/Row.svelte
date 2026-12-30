<!-- A line of a list: what it is, a note under it, and its result at the end. -->
<script lang="ts">
	import type { Snippet } from 'svelte';
	let { title, note, children }: { title: string; note?: string; children?: Snippet } = $props();
</script>

<li class="flex min-w-0 items-center justify-between gap-3 border-t py-2.5 first:border-t-0 first:pt-0">
	<div class="min-w-0">
		<div class="text-sm font-medium break-words" dir="auto">{title}</div>
		{#if note}<div class="text-xs break-words text-muted-foreground" dir="auto">{note}</div>{/if}
	</div>
	{#if children}<div class="flex max-w-[55%] shrink-0 flex-wrap justify-end gap-1">{@render children()}</div>{/if}
</li>
