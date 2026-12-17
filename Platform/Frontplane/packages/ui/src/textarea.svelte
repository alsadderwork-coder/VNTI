<script lang="ts" module>
	export const textareaClass =
		'border-input flex min-h-20 w-full min-w-0 rounded-lg border bg-card px-3 py-2 text-base font-normal outline-none placeholder:text-muted-foreground focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-60 md:text-sm';
</script>

<script lang="ts">
	import type { HTMLTextareaAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, value = $bindable(), ...rest }: HTMLTextareaAttributes = $props();
</script>

<textarea
	bind:value
	class={cn(textareaClass, className)}
	{...rest}
></textarea>
