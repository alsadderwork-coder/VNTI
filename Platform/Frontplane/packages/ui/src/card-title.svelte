<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { HTMLAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, children, ...rest }: HTMLAttributes<HTMLDivElement> & { children?: Snippet } = $props();
</script>

<div data-slot="card-title" class={cn('text-base leading-snug font-semibold tracking-tight break-words sm:text-[1.0625rem]', className)} {...rest}>{@render children?.()}</div>
