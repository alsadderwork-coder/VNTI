<script lang="ts" module>
	export const selectClass =
		'border-input min-h-10 w-full min-w-0 rounded-lg border bg-card px-3 py-1 text-base font-normal outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-60 md:min-h-9 md:text-sm';
</script>

<script lang="ts">
	import type { HTMLSelectAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, value = $bindable(), children, ...rest }: HTMLSelectAttributes = $props();
</script>

<select bind:value class={cn(selectClass, className)} {...rest}>
	{@render children?.()}
</select>
