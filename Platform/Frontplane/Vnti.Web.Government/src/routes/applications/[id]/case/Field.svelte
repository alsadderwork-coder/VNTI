<script lang="ts">
	import type { Snippet } from 'svelte';
	let { label, note, mono = false, children }: { label: string; note?: string; mono?: boolean; children: Snippet } = $props();
</script>

<div class="min-w-0">
	<dt class="text-xs text-muted-foreground" dir="auto">{label}</dt>
	<dd class={['text-sm font-medium break-words', mono && 'font-mono']}>{@render children()}{#if note}<span class="block text-xs font-normal text-muted-foreground">{note}</span>{/if}</dd>
</div>
