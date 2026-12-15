<script lang="ts">
	import type { HTMLSelectAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, value = $bindable(), children, ...rest }: HTMLSelectAttributes = $props();
</script>

<select bind:value class={cn('border-input h-9 w-full rounded-md border bg-transparent px-3 py-1 text-sm shadow-xs outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50', className)} {...rest}>
	{@render children?.()}
</select>
