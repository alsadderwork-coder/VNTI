<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { HTMLAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	let { class: className, children, ...rest }: HTMLAttributes<HTMLDivElement> & { children?: Snippet } = $props();
</script>

<div data-slot="card" class={cn('rounded-2xl border bg-card text-card-foreground shadow-soft flex flex-col gap-4 py-5 animate-enter transition-shadow duration-300', className)} {...rest}>{@render children?.()}</div>
