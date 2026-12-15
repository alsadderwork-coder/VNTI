<script lang="ts" module>
	export type BadgeVariant = 'default' | 'secondary' | 'outline' | 'destructive' | 'success' | 'warning';
	const variants: Record<BadgeVariant, string> = {
		default: 'bg-primary text-primary-foreground border-transparent',
		secondary: 'bg-secondary text-secondary-foreground border-transparent',
		outline: 'text-foreground',
		destructive: 'bg-destructive text-white border-transparent',
		success: 'bg-success text-white border-transparent',
		warning: 'bg-warning text-black border-transparent'
	};
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import { cn } from './utils.js';

	let { variant = 'default', class: className, children }: { variant?: BadgeVariant; class?: string; children?: Snippet } = $props();
</script>

<span class={cn('inline-flex w-fit items-center justify-center rounded-md border px-2 py-0.5 text-xs font-medium whitespace-nowrap', variants[variant], className)}>{@render children?.()}</span>
