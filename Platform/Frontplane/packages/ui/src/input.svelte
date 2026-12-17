<script lang="ts" module>
	/** Look of every text field. 16px text on phones, or iOS zooms the page when the field is tapped. */
	export const inputClass =
		'border-input flex min-h-10 w-full min-w-0 rounded-lg border bg-card px-3 py-1 text-base font-normal outline-none transition-[color,box-shadow,border-color] duration-200 placeholder:text-muted-foreground focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-60 md:min-h-9 md:text-sm file:me-3 file:rounded-md file:border-0 file:bg-muted file:px-2.5 file:py-1.5 file:text-sm file:font-medium file:text-foreground';
</script>

<script lang="ts">
	import type { HTMLInputAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, value = $bindable(), ...rest }: HTMLInputAttributes = $props();
</script>

<input
	bind:value
	class={cn(inputClass, className)}
	{...rest}
/>
