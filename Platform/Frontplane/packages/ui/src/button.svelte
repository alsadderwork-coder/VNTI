<script lang="ts" module>
	export type ButtonVariant = 'default' | 'secondary' | 'outline' | 'destructive' | 'ghost' | 'link';
	export type ButtonSize = 'default' | 'sm' | 'lg';

	const variants: Record<ButtonVariant, string> = {
		default: 'bg-primary text-primary-foreground shadow-xs hover:bg-primary/90',
		secondary: 'bg-secondary text-secondary-foreground shadow-xs hover:bg-secondary/80',
		outline: 'border bg-background shadow-xs hover:bg-accent hover:text-accent-foreground',
		destructive: 'bg-destructive text-white shadow-xs hover:bg-destructive/90',
		ghost: 'hover:bg-accent hover:text-accent-foreground',
		link: 'text-primary underline-offset-4 hover:underline'
	};
	const sizes: Record<ButtonSize, string> = {
		default: 'h-9 px-4 py-2',
		sm: 'h-8 rounded-md px-3 text-xs',
		lg: 'h-10 rounded-md px-6'
	};

	export function buttonClass(variant: ButtonVariant = 'default', size: ButtonSize = 'default'): string {
		return `inline-flex items-center justify-center gap-2 whitespace-nowrap rounded-md text-sm font-medium transition-all disabled:pointer-events-none disabled:opacity-50 focus-visible:ring-[3px] focus-visible:ring-ring/50 outline-none ${variants[variant]} ${sizes[size]}`;
	}
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { HTMLButtonAttributes } from 'svelte/elements';
	import { cn } from './utils.js';

	type Props = HTMLButtonAttributes & { variant?: ButtonVariant; size?: ButtonSize; href?: string; target?: string; children?: Snippet };
	let { class: className, variant = 'default', size = 'default', href, target, type = 'button', children, ...rest }: Props = $props();
</script>

{#if href}
	<a {href} {target} rel={target === '_blank' ? 'noopener noreferrer' : undefined} class={cn(buttonClass(variant, size), className)}>{@render children?.()}</a>
{:else}
	<button {type} class={cn(buttonClass(variant, size), className)} {...rest}>{@render children?.()}</button>
{/if}
