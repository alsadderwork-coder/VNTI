<script lang="ts">
	import type { Snippet } from 'svelte';
	let { label, children }: { label: string; children: Snippet } = $props();
</script>

<details class="text-sm">
	<summary class="w-fit cursor-pointer rounded py-1 font-medium text-primary hover:underline">{label}</summary>
	<div class="grid gap-2 pt-1 text-xs text-muted-foreground">{@render children()}</div>
</details>
