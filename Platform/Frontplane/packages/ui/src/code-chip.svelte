<script lang="ts">
	import { Check, Copy } from '@lucide/svelte';

	/** A code in a mono chip with a copy button (AMAN list pages). */
	let { value, copyLabel = 'Copy' }: { value: string; copyLabel?: string } = $props();
	let copied = $state(false);
	async function copy() {
		await navigator.clipboard?.writeText(value);
		copied = true;
		setTimeout(() => (copied = false), 1200);
	}
</script>

<span class="inline-flex items-center gap-1 rounded-md border bg-muted px-1.5 py-0.5 font-mono text-xs">
	{value}
	<button type="button" class="rounded p-0.5 text-muted-foreground transition-colors hover:text-foreground" aria-label={copyLabel} onclick={copy}>
		{#if copied}<Check class="size-3 text-success" />{:else}<Copy class="size-3" />{/if}
	</button>
</span>
