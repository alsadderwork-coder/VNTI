<script lang="ts" module>
	import type { Component } from 'svelte';

	export interface NavItem {
		href: string;
		label: string;
		icon?: Component<{ class?: string }>;
		/** Optional group heading shown above the item when it changes. */
		group?: string;
	}

	/** Breadcrumbs from the navigation: group, the matching page, then "details" for anything deeper. */
	export function crumbsFor(items: NavItem[], path: string, details: string): { label: string; href?: string }[] {
		const match = items
			.filter((i) => path === i.href || path.startsWith(i.href + '/'))
			.sort((a, b) => b.href.length - a.href.length)[0];
		if (!match) return [];
		const crumbs: { label: string; href?: string }[] = [];
		if (match.group) crumbs.push({ label: match.group });
		crumbs.push({ label: match.label, href: match.href });
		if (path !== match.href) crumbs.push({ label: details });
		return crumbs;
	}

	/** Animated page change through the View Transitions API; skipped where unsupported or motion is reduced. */
	export function viewTransition(complete: Promise<void>): Promise<void> | undefined {
		const doc = document as Document & { startViewTransition?: (cb: () => Promise<void>) => unknown };
		if (!doc.startViewTransition || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
		return new Promise((resolve) => {
			doc.startViewTransition!(async () => {
				resolve();
				await complete;
			});
		});
	}
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import { PanelLeftClose, PanelLeftOpen, Search, Menu } from '@lucide/svelte';
	import { cn } from './utils.js';
	import Breadcrumbs from './breadcrumbs.svelte';
	import CommandMenu from './command-menu.svelte';

	/**
	 * Portal frame (ADR-029, modernised by ADR-038): sidebar with grouped icon navigation that collapses to an
	 * icon rail (remembered in a cookie), a glass header with breadcrumbs, a Ctrl+K page finder and the caller's
	 * actions, and the page on a soft canvas with an animated page change. On small screens the sidebar is a
	 * drawer. Logical properties keep it right-to-left safe.
	 */
	let {
		brand,
		subtitle,
		items,
		current,
		user,
		breadcrumbs = [],
		collapsed = $bindable(false),
		labels = {},
		wide = false,
		header,
		footer,
		children
	}: {
		brand: string;
		subtitle?: string;
		items: NavItem[];
		current: string;
		user?: { name: string; detail?: string } | null;
		breadcrumbs?: { label: string; href?: string }[];
		collapsed?: boolean;
		labels?: { search?: string; searchEmpty?: string; collapse?: string; expand?: string; openMenu?: string; closeMenu?: string };
		/** Full-bleed page (the workflow designer): no padding, sidebar forced to the rail. */
		wide?: boolean;
		header?: Snippet;
		footer?: Snippet;
		children: Snippet;
	} = $props();

	let open = $state(false);
	let finder = $state(false);
	const rail = $derived(collapsed || wide);
	const active = (href: string) => (href === '/' ? current === '/' : current === href || current.startsWith(href + '/'));
	const initials = (name: string) =>
		name
			.split(/\s+/)
			.filter(Boolean)
			.slice(0, 2)
			.map((w) => w[0]!.toUpperCase())
			.join('') || 'U';

	function toggle() {
		collapsed = !collapsed;
		document.cookie = `vnti-sidebar=${collapsed ? 'rail' : 'full'}; path=/; max-age=31536000; samesite=lax`;
	}
</script>

<CommandMenu bind:open={finder} items={items.map((i) => ({ href: i.href, label: i.label, group: i.group, icon: i.icon }))} placeholder={labels.search} empty={labels.searchEmpty} />

<div class="flex min-h-screen bg-background">
	{#if open}
		<button type="button" aria-label={labels.closeMenu ?? 'Close menu'} class="fixed inset-0 z-30 bg-black/30 backdrop-blur-[1px] animate-fade md:hidden print:hidden" onclick={() => (open = false)}></button>
	{/if}
	<aside
		class={cn(
			'fixed inset-y-0 start-0 z-40 flex w-64 flex-col border-e border-sidebar-border bg-sidebar text-sidebar-foreground transition-[width,transform] duration-300 ease-out-expo md:sticky md:top-0 md:h-screen print:hidden',
			rail && 'md:w-[4.5rem]',
			// Off-canvas only below md; ltr/rtl variants would otherwise outrank md:translate-x-0.
			!open && 'max-md:ltr:-translate-x-full max-md:rtl:translate-x-full'
		)}>
		<a href="/" class="flex items-center gap-3 px-4 py-5" onclick={() => (open = false)}>
			<span class="brand-gradient flex size-10 shrink-0 items-center justify-center rounded-xl text-sm font-bold tracking-wider text-white shadow-lift">V</span>
			<span class={cn('grid leading-tight transition-opacity duration-200', rail && 'md:pointer-events-none md:opacity-0')}>
				<span class="font-semibold tracking-tight">{brand}</span>
				{#if subtitle}<span class="truncate text-xs text-sidebar-muted">{subtitle}</span>{/if}
			</span>
		</a>
		<nav class="flex-1 overflow-x-hidden overflow-y-auto px-3 pb-4" aria-label="Main">
			{#each items as item, i (item.href)}
				{#if item.group && item.group !== items[i - 1]?.group}
					<div class={cn('px-3 pt-4 pb-1 text-[11px] font-semibold tracking-wider whitespace-nowrap text-sidebar-muted uppercase transition-opacity', rail && 'md:opacity-0')}>{item.group}</div>
				{/if}
				{@const Icon = item.icon}
				<a
					href={item.href}
					title={rail ? item.label : undefined}
					onclick={() => (open = false)}
					aria-current={active(item.href) ? 'page' : undefined}
					class={cn(
						'group relative mb-0.5 flex items-center gap-3 rounded-lg px-3 py-2 text-sm text-sidebar-muted transition-all duration-200 hover:bg-sidebar-accent/60 hover:text-sidebar-primary',
						active(item.href) &&
							"bg-sidebar-accent font-medium text-sidebar-accent-foreground after:absolute after:inset-y-1.5 after:start-0 after:w-1 after:rounded-e-full after:bg-sidebar-primary after:content-['']"
					)}>
					{#if Icon}<Icon class="size-5 shrink-0 transition-transform duration-200 group-hover:scale-110" />{/if}
					<span class={cn('truncate transition-opacity duration-200', rail && 'md:opacity-0')}>{item.label}</span>
				</a>
			{/each}
		</nav>
		<button
			type="button"
			onclick={toggle}
			class={cn('mx-3 mb-2 hidden items-center gap-3 rounded-lg px-3 py-2 text-sm text-sidebar-muted transition-colors hover:bg-sidebar-accent/60 hover:text-sidebar-primary md:flex', wide && 'md:hidden')}
			aria-label={collapsed ? (labels.expand ?? 'Expand') : (labels.collapse ?? 'Collapse')}>
			{#if collapsed}<PanelLeftOpen class="size-5 shrink-0 rtl:rotate-180" />{:else}<PanelLeftClose class="size-5 shrink-0 rtl:rotate-180" />{/if}
			<span class={cn('truncate', rail && 'md:hidden')}>{labels.collapse ?? 'Collapse'}</span>
		</button>
		{#if user}
			<div class="border-t border-sidebar-border p-3">
				<div class="flex items-center gap-3 px-1 py-2">
					<span class="brand-gradient flex size-9 shrink-0 items-center justify-center rounded-full text-xs font-semibold text-white">{initials(user.name)}</span>
					<span class={cn('grid min-w-0 leading-tight', rail && 'md:hidden')}>
						<span class="truncate text-sm font-medium">{user.name}</span>
						{#if user.detail}<span class="truncate text-xs text-sidebar-muted">{user.detail}</span>{/if}
					</span>
				</div>
				<div class={cn(rail && 'md:hidden')}>{@render footer?.()}</div>
			</div>
		{/if}
	</aside>

	<div class="flex min-w-0 flex-1 flex-col">
		<header class="sticky top-0 z-20 flex h-14 items-center gap-2 border-b bg-card/70 px-4 backdrop-blur-xl backdrop-saturate-150 print:hidden">
			<button type="button" class="rounded-lg p-2 hover:bg-accent md:hidden" aria-label={labels.openMenu ?? 'Open menu'} aria-expanded={open} onclick={() => (open = true)}>
				<Menu class="size-5" />
			</button>
			<div class="hidden min-w-0 md:block"><Breadcrumbs items={breadcrumbs} /></div>
			<span class="truncate text-sm font-medium md:hidden">{breadcrumbs.at(-1)?.label ?? brand}</span>
			<div class="ms-auto flex items-center gap-1 text-sm">
				<button
					type="button"
					onclick={() => (finder = true)}
					class="hidden h-9 items-center gap-2 rounded-lg border bg-card px-3 text-muted-foreground shadow-xs transition-colors hover:border-primary/30 hover:text-foreground sm:inline-flex">
					<Search class="size-4" /><span class="text-sm">{labels.search ?? 'Go to…'}</span>
					<kbd class="ms-4 rounded border bg-muted px-1.5 py-0.5 font-mono text-[10px]">Ctrl K</kbd>
				</button>
				{@render header?.()}
			</div>
		</header>
		<main class={cn('min-w-0 flex-1 [view-transition-name:main]', wide ? 'flex flex-col' : 'p-4 md:p-6 lg:p-8')}>{@render children()}</main>
	</div>
</div>
