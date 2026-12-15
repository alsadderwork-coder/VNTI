<script lang="ts">
	import type { HTMLInputAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, value = $bindable(), ...rest }: HTMLInputAttributes = $props();
</script>

<input
	bind:value
	class={cn(
		'border-input flex h-9 w-full min-w-0 rounded-lg border bg-card px-3 py-1 text-base shadow-xs outline-none transition-[color,box-shadow,border-color] duration-200 placeholder:text-muted-foreground focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50 md:text-sm',
		className
	)}
	{...rest}
/>
