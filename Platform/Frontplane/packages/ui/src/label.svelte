<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { HTMLLabelAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, children, ...rest }: HTMLLabelAttributes & { children?: Snippet } = $props();
</script>

<label class={cn('flex min-w-0 flex-col gap-1.5 text-sm leading-snug font-medium', className)} {...rest}>{@render children?.()}</label>
