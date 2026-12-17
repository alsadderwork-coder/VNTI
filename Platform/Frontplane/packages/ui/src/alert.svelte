<script lang="ts">
	import type { Snippet } from 'svelte';
	import { cn } from './utils.js';

	let { variant = 'default', title, class: className, children }: { variant?: 'default' | 'destructive'; title?: string; class?: string; children?: Snippet } = $props();
</script>

<div role="alert" class={cn('relative w-full rounded-lg border px-4 py-3 text-sm break-words animate-pop', variant === 'destructive' ? 'text-destructive border-destructive/40 bg-destructive/5' : 'bg-info-subtle/60 border-info/20', className)}>
	{#if title}<div class="mb-1 font-medium">{title}</div>{/if}
	<div class="text-sm">{@render children?.()}</div>
</div>
