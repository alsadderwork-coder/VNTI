<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { HTMLLabelAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, children, ...rest }: HTMLLabelAttributes & { children?: Snippet } = $props();
</script>

<label class={cn('flex flex-col gap-1.5 text-sm leading-none font-medium select-none', className)} {...rest}>{@render children?.()}</label>
