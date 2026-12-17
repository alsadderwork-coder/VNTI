<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { HTMLAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, children, ...rest }: HTMLAttributes<HTMLDivElement> & { children?: Snippet } = $props();
</script>

<div data-slot="card-footer" class={cn('flex flex-wrap items-center gap-2 px-4 sm:px-5', className)} {...rest}>{@render children?.()}</div>
