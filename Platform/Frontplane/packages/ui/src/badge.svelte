<script lang="ts" module>
	export type BadgeVariant = 'default' | 'secondary' | 'outline' | 'destructive' | 'success' | 'warning' | 'info';
	const variants: Record<BadgeVariant, string> = {
		default: 'bg-primary/10 text-primary border-primary/20',
		secondary: 'bg-secondary text-secondary-foreground border-transparent',
		outline: 'text-foreground',
		destructive: 'bg-destructive/10 text-destructive border-destructive/25',
		success: 'bg-success-subtle text-success border-success/25',
		warning: 'bg-warning-subtle text-warning border-warning/30',
		info: 'bg-info-subtle text-info border-info/25'
	};
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import { cn } from './utils.js';

	let { variant = 'default', class: className, children }: { variant?: BadgeVariant; class?: string; children?: Snippet } = $props();
</script>

<span class={cn('inline-flex w-fit items-center justify-center gap-1 max-w-full rounded-md border px-2 py-0.5 text-xs font-medium md:whitespace-nowrap', variants[variant], className)}>{@render children?.()}</span>
