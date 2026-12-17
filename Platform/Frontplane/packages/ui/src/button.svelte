<script lang="ts" module>
	export type ButtonVariant = 'default' | 'secondary' | 'outline' | 'destructive' | 'ghost' | 'link';
	export type ButtonSize = 'default' | 'sm' | 'lg' | 'icon';

	const variants: Record<ButtonVariant, string> = {
		default: 'bg-primary text-primary-foreground hover:bg-primary/90',
		secondary: 'bg-secondary text-secondary-foreground hover:bg-secondary/80',
		outline: 'border border-primary/40 bg-card text-primary hover:border-primary hover:bg-primary/5',
		destructive: 'bg-destructive text-white hover:bg-destructive/90',
		ghost: 'hover:bg-accent hover:text-accent-foreground',
		link: 'text-primary underline-offset-4 hover:underline'
	};
	const sizes: Record<ButtonSize, string> = {
		default: 'min-h-10 px-4 py-2 md:min-h-9',
		sm: 'min-h-9 px-3 py-1 text-[0.8125rem] md:min-h-8',
		lg: 'min-h-11 px-6 py-2',
		icon: 'size-10 md:size-9'
	};

	export function buttonClass(variant: ButtonVariant = 'default', size: ButtonSize = 'default'): string {
		return `inline-flex items-center justify-center gap-2 rounded-(--btn-radius) text-center text-sm leading-tight font-medium md:whitespace-nowrap transition-[color,background-color,border-color,box-shadow,transform] duration-200 active:scale-[0.98] disabled:pointer-events-none disabled:opacity-50 focus-visible:ring-[3px] focus-visible:ring-ring/50 outline-none [&_svg]:size-4 [&_svg]:shrink-0 ${variants[variant]} ${sizes[size]}`;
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
