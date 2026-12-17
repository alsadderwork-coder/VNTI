<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { HTMLAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, children, ...rest }: HTMLAttributes<HTMLDivElement> & { children?: Snippet } = $props();
</script>

<div data-slot="card" class={cn('flex min-w-0 flex-col gap-4 rounded-xl border bg-card py-4 text-card-foreground shadow-soft animate-enter sm:py-5', className)} {...rest}>{@render children?.()}</div>
