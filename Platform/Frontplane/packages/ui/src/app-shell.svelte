<script lang="ts" module>
	import type { Component } from 'svelte';

	export interface NavItem {
		href: string;
		label: string;
		icon?: Component<{ class?: string }>;
		/** Optional group heading shown above the item when it changes. */
		group?: string;
	}
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import { cn } from './utils.js';

	/**
	 * Portal frame after the AMAN layout (ADR-024): a white sidebar with icon navigation and the signed-in
	 * user at the bottom, a slim header with the page context, and the page on a soft grey canvas. On small
	 * screens the sidebar becomes a drawer behind a menu button. Logical properties keep it right-to-left safe.
	 */
	let {
		brand,
		subtitle,
		items,
		current,
		user,
		header,
		footer,
		children
	}: {
		brand: string;
		subtitle?: string;
		items: NavItem[];
		current: string;
		user?: { name: string; detail?: string } | null;
		/** Right side of the header: language switch, sign-out and so on. */
		header?: Snippet;
		/** Bottom of the sidebar under the user block (for example the sign-out form). */
		footer?: Snippet;
		children: Snippet;
	} = $props();

	let open = $state(false);
	const active = (href: string) => (href === '/' ? current === '/' : current === href || current.startsWith(href + '/'));
	const initials = (name: string) =>
		name
			.split(/\s+/)
			.filter(Boolean)
			.slice(0, 2)
			.map((w) => w[0]!.toUpperCase())
			.join('') || 'U';
</script>

<div class="flex min-h-screen bg-background">
	{#if open}
		<button type="button" aria-label="Close menu" class="fixed inset-0 z-30 bg-black/30 md:hidden print:hidden" onclick={() => (open = false)}></button>
	{/if}
	<aside
		class={cn(
			'fixed inset-y-0 start-0 z-40 flex w-64 flex-col border-e border-sidebar-border bg-sidebar text-sidebar-foreground transition-transform md:sticky md:top-0 md:h-screen print:hidden',
			// Off-canvas only below md; ltr/rtl variants would otherwise outrank md:translate-x-0.
			!open && 'max-md:ltr:-translate-x-full max-md:rtl:translate-x-full'
		)}>
		<a href="/" class="flex items-center gap-3 px-5 py-5" onclick={() => (open = false)}>
			<span class="flex size-9 items-center justify-center rounded-lg bg-brand-navy text-sm font-bold tracking-wider text-white">V</span>
			<span class="grid leading-tight">
				<span class="font-semibold tracking-tight">{brand}</span>
				{#if subtitle}<span class="text-xs text-sidebar-muted">{subtitle}</span>{/if}
			</span>
		</a>
		<nav class="flex-1 overflow-y-auto px-3 pb-4" aria-label="Main">
			{#each items as item, i (item.href)}
				{#if item.group && item.group !== items[i - 1]?.group}
					<div class="px-3 pt-4 pb-1 text-[11px] font-semibold tracking-wider text-sidebar-muted uppercase">{item.group}</div>
				{/if}
				{@const Icon = item.icon}
				<a
					href={item.href}
					onclick={() => (open = false)}
					aria-current={active(item.href) ? 'page' : undefined}
					class={cn(
						'relative mb-0.5 flex items-center gap-3 rounded-md px-3 py-2 text-sm text-sidebar-muted transition-colors hover:text-sidebar-primary',
						active(item.href) &&
							"bg-sidebar-accent font-medium text-sidebar-accent-foreground after:absolute after:inset-y-1.5 after:start-0 after:w-1 after:rounded-e-full after:bg-sidebar-primary after:content-['']"
					)}>
					{#if Icon}<Icon class="size-5 shrink-0" />{/if}
					<span class="truncate">{item.label}</span>
				</a>
			{/each}
		</nav>
		{#if user}
			<div class="border-t border-sidebar-border p-3">
				<div class="flex items-center gap-3 px-2 py-2">
					<span class="flex size-9 shrink-0 items-center justify-center rounded-full bg-sidebar-accent text-xs font-semibold text-sidebar-accent-foreground">{initials(user.name)}</span>
					<span class="grid min-w-0 leading-tight">
						<span class="truncate text-sm font-medium">{user.name}</span>
						{#if user.detail}<span class="truncate text-xs text-sidebar-muted">{user.detail}</span>{/if}
					</span>
				</div>
				{@render footer?.()}
			</div>
		{/if}
	</aside>

	<div class="flex min-w-0 flex-1 flex-col">
		<header class="sticky top-0 z-20 flex h-14 items-center gap-2 border-b bg-card/90 px-4 backdrop-blur print:hidden">
			<button type="button" class="rounded-md p-2 hover:bg-accent md:hidden" aria-label="Open menu" aria-expanded={open} onclick={() => (open = true)}>
				<svg viewBox="0 0 24 24" class="size-5" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M4 6h16M4 12h16M4 18h16" /></svg>
			</button>
			<span class="truncate text-sm font-medium md:hidden">{brand}</span>
			<div class="ms-auto flex items-center gap-1 text-sm">{@render header?.()}</div>
		</header>
		<main class="min-w-0 flex-1 p-4 md:p-6 lg:p-8">{@render children()}</main>
	</div>
</div>
