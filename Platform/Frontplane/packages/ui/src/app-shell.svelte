<script lang="ts" module>
	import type { Component } from 'svelte';

	export interface NavItem {
		href: string;
		label: string;
		icon?: Component<{ class?: string }>;
		/** Optional group heading shown above the item when it changes. */
		group?: string;
		/** Work waiting behind the item: a round number, red when something is late. Nothing at zero. */
		count?: { value: number; late: boolean; label: string };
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
	import { tick, type Snippet } from 'svelte';
	import { PanelLeftClose, PanelLeftOpen, Search, Menu, X } from '@lucide/svelte';
	import { cn } from './utils.js';
	import BrandMark from './brand-mark.svelte';
	import Breadcrumbs from './breadcrumbs.svelte';
	import CommandMenu from './command-menu.svelte';
	import UserMenu from './user-menu.svelte';

	/**
	 * Portal frame (ADR-029, ADR-046): grouped icon navigation, a header with breadcrumbs, the page finder (Ctrl+K),
	 * the caller's actions and the user menu, and the page on a neutral canvas.
	 *
	 * Below md the sidebar is a drawer. From md to lg it is an icon strip that opens over the page, so a tablet
	 * keeps its width for the content. From lg it is the full sidebar, or the strip when the user collapsed it
	 * (remembered in a cookie). Logical properties keep it right-to-left safe.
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
		userMenu,
		children
	}: {
		brand: string;
		subtitle?: string;
		items: NavItem[];
		current: string;
		user?: { name: string; detail?: string } | null;
		breadcrumbs?: { label: string; href?: string }[];
		collapsed?: boolean;
		labels?: { search?: string; searchEmpty?: string; collapse?: string; expand?: string; openMenu?: string; closeMenu?: string; account?: string; main?: string };
		/** Full-bleed page (the workflow designer): less padding, sidebar forced to the icon strip. */
		wide?: boolean;
		header?: Snippet;
		/** Actions below the navigation, such as sign-out. */
		footer?: Snippet;
		/** Actions in the user menu of the header. */
		userMenu?: Snippet;
		children: Snippet;
	} = $props();

	let open = $state(false);
	let finder = $state(false);
	let menuButton = $state<HTMLButtonElement | null>(null);
	let drawer = $state<HTMLElement | null>(null);
	let nav = $state<HTMLElement | null>(null);
	const rail = $derived(collapsed || wide);
	// Only the most specific match is the current page, so "Workflows" is not lit on "Reusable blocks".
	const activeHref = $derived(
		items.filter((i) => (i.href === '/' ? current === '/' : current === i.href || current.startsWith(i.href + '/'))).sort((a, b) => b.href.length - a.href.length)[0]?.href
	);
	// Text that the icon strip hides: always from md to lg, and from lg when collapsed, unless the drawer is open.
	const stripHidden = $derived(open ? '' : cn('md:max-lg:hidden', rail && 'lg:hidden'));

	// On a short screen the current page's link can lie below the fold of the navigation. Only the navigation scrolls.
	$effect(() => {
		const link = activeHref && nav?.querySelector<HTMLElement>('[aria-current=page]');
		if (!nav || !link) return;
		const [box, at] = [nav.getBoundingClientRect(), link.getBoundingClientRect()];
		if (at.top < box.top) nav.scrollTop += at.top - box.top - 12;
		else if (at.bottom > box.bottom) nav.scrollTop += at.bottom - box.bottom + 12;
	});

	function toggle() {
		collapsed = !collapsed;
		document.cookie = `vnti-sidebar=${collapsed ? 'rail' : 'full'}; path=/; max-age=31536000; samesite=lax`;
	}
	async function show() {
		open = true;
		await tick();
		// The drawer itself, not a button in it: with reduced motion its contents become visible some frames later.
		drawer?.focus();
	}
	async function hide() {
		if (!open) return;
		open = false;
		await tick(); // until then the page, and with it the button, is inert
		menuButton?.focus();
	}

	// From lg the sidebar is always there. A window made wider must not leave the page inert.
	$effect(() => {
		if (!open) return;
		const large = matchMedia('(min-width: 64rem)');
		const close = () => large.matches && (open = false);
		large.addEventListener('change', close);
		return () => large.removeEventListener('change', close);
	});
</script>

<svelte:window onkeydown={(e) => e.key === 'Escape' && hide()} />

<CommandMenu bind:open={finder} items={items.map((i) => ({ href: i.href, label: i.label, group: i.group, icon: i.icon }))} placeholder={labels.search} empty={labels.searchEmpty} />

<div class="flex min-h-screen bg-background">
	{#if open}
		<button type="button" tabindex="-1" aria-label={labels.closeMenu ?? 'Close menu'} class="fixed inset-0 z-40 bg-black/40 animate-fade lg:hidden print:hidden" onclick={hide}></button>
	{/if}
	<!-- Keeps the width of the fixed sidebar free. -->
	<div aria-hidden="true" class={cn('hidden shrink-0 transition-[width] duration-200 md:block md:w-16 print:hidden', !rail && 'lg:w-68')}></div>
	<aside
		bind:this={drawer}
		tabindex="-1"
		class={cn(
			'outline-none fixed inset-y-0 start-0 flex flex-col border-e border-sidebar-border bg-sidebar text-sidebar-foreground duration-200 ease-out-expo print:hidden',
			// Visibility is animated on closing only: a drawer that is still hidden cannot take the keyboard focus.
			open ? 'z-50 w-[min(20rem,calc(100vw-3rem))] shadow-lift transition-[width,transform] lg:z-30 lg:shadow-none' : 'z-30 w-68 transition-[width,transform,visibility] max-md:invisible max-md:ltr:-translate-x-full max-md:rtl:translate-x-full md:w-16',
			rail ? 'lg:w-16' : 'lg:w-68'
		)}>
		<div class="flex h-14 shrink-0 items-center gap-3 border-b border-sidebar-border px-3">
			<a href="/" class="flex min-w-0 flex-1 items-center gap-3" onclick={() => (open = false)} aria-label={brand}>
				<BrandMark />
				<span class={cn('grid min-w-0 leading-tight', stripHidden)}>
					<span class="truncate font-semibold tracking-tight">{brand}</span>
					{#if subtitle}<span class="truncate text-xs text-sidebar-muted">{subtitle}</span>{/if}
				</span>
			</a>
			<button type="button" data-drawer-close class={cn('size-10 shrink-0 items-center justify-center rounded-lg text-sidebar-muted hover:bg-sidebar-accent lg:hidden', open ? 'inline-flex' : 'hidden')} aria-label={labels.closeMenu ?? 'Close menu'} onclick={hide}><X class="size-5" /></button>
		</div>
		<nav bind:this={nav} class="flex-1 overflow-x-hidden overflow-y-auto overscroll-contain px-3 py-3 [scrollbar-width:thin]" aria-label={labels.main ?? 'Main'}>
			{#each items as item, i (item.href)}
				{#if item.group && item.group !== items[i - 1]?.group}
					<div class={cn('px-3 pt-3 pb-1 text-[11px] font-semibold tracking-wider whitespace-nowrap text-sidebar-muted uppercase', i === 0 && 'pt-1', stripHidden)}>{item.group}</div>
					{#if i > 0 && !open}<div aria-hidden="true" class={cn('mx-2 my-2 hidden border-t border-sidebar-border md:max-lg:block', rail && 'lg:block')}></div>{/if}
				{/if}
				{@const Icon = item.icon}
				{@const on = item.href === activeHref}
				<a
					href={item.href}
					title={item.count?.value ? `${item.label}, ${item.count.label}` : item.label}
					onclick={() => (open = false)}
					aria-current={on ? 'page' : undefined}
					aria-label={item.count?.value ? `${item.label}, ${item.count.label}` : item.label}
					class={cn(
						'relative mb-px flex min-h-10 items-center gap-3 rounded-md px-2.5 py-1.5 text-sm md:min-h-9 text-sidebar-muted transition-colors duration-150 hover:bg-sidebar-accent/60 hover:text-sidebar-accent-foreground',
						on && "bg-sidebar-accent font-semibold text-sidebar-accent-foreground before:absolute before:inset-y-2 before:start-0 before:w-1 before:rounded-e-full before:bg-sidebar-primary before:content-['']"
					)}>
					{#if Icon}
						<span class="relative shrink-0">
							<Icon class="size-5" />
							<!-- The icon strip has no room for the number: a dot. -->
							{#if item.count?.value && !open}<span class={cn('absolute -end-1 -top-1 hidden size-2.5 rounded-full ring-2 ring-sidebar md:max-lg:block', rail && 'lg:block', item.count.late ? 'bg-destructive' : 'bg-sidebar-primary')}></span>{/if}
						</span>
					{/if}
					<span class={cn('min-w-0 flex-1 leading-snug', stripHidden)}>{item.label}</span>
					{#if item.count?.value}<span class={cn('inline-flex h-5 min-w-5 shrink-0 items-center justify-center rounded-full px-1.5 text-[11px] font-semibold tabular-nums', item.count.late ? 'bg-destructive text-white dark:text-black' : 'bg-sidebar-primary text-sidebar', stripHidden)}>{item.count.value > 99 ? '99+' : item.count.value}</span>{/if}
				</a>
			{/each}
		</nav>
		<div class="shrink-0 border-t border-sidebar-border p-3">
			<button
				type="button"
				onclick={toggle}
				class={cn('hidden min-h-10 w-full items-center gap-3 rounded-md px-2.5 py-2 text-sm text-sidebar-muted transition-colors hover:bg-sidebar-accent/60 hover:text-sidebar-accent-foreground', !wide && 'lg:flex')}
				title={collapsed ? (labels.expand ?? 'Expand') : (labels.collapse ?? 'Collapse')}
				aria-label={collapsed ? (labels.expand ?? 'Expand') : (labels.collapse ?? 'Collapse')}>
				{#if collapsed}<PanelLeftOpen class="size-5 shrink-0 rtl:rotate-180" />{:else}<PanelLeftClose class="size-5 shrink-0 rtl:rotate-180" />{/if}
				<span class={cn('truncate', rail && 'lg:hidden')}>{labels.collapse ?? 'Collapse'}</span>
			</button>
			{#if user}
				<div class={cn('grid gap-2 px-1 pt-1', stripHidden)}>
					<div class="grid min-w-0 leading-tight lg:pt-2">
						<span class="truncate text-sm font-medium"><bdi>{user.name}</bdi></span>
						{#if user.detail}<span class="truncate text-xs text-sidebar-muted"><bdi>{user.detail}</bdi></span>{/if}
					</div>
					{@render footer?.()}
				</div>
			{/if}
		</div>
	</aside>

	<!-- Out of reach for the keyboard and screen readers while the drawer covers it. -->
	<div class="flex min-w-0 flex-1 flex-col" inert={open}>
		<header class="sticky top-0 z-20 flex h-14 items-center gap-2 border-b bg-card px-3 sm:px-4 md:px-6 print:hidden">
			<button bind:this={menuButton} type="button" class="inline-flex size-10 shrink-0 items-center justify-center rounded-lg hover:bg-accent lg:hidden" aria-label={labels.openMenu ?? 'Open menu'} aria-expanded={open} onclick={show}>
				<Menu class="size-5" />
			</button>
			<div class="hidden min-w-0 md:block"><Breadcrumbs items={breadcrumbs} /></div>
			<span class="min-w-0 truncate text-sm font-semibold md:hidden">{breadcrumbs.filter((b) => b.href).at(-1)?.label ?? brand}</span>
			<div class="ms-auto flex shrink-0 items-center gap-1 rounded-full bg-muted p-1 text-sm">
				<button type="button" onclick={() => (finder = true)} aria-label={labels.search ?? 'Go to…'} class="inline-flex h-9 min-w-9 items-center justify-center gap-2 rounded-full px-2.5 text-muted-foreground transition-colors hover:bg-card hover:text-foreground">
					<Search class="size-4" /><span class="hidden xl:inline">{labels.search ?? 'Go to…'}</span>
					<kbd class="ms-2 hidden rounded border bg-card px-1.5 py-0.5 font-mono text-[10px] xl:inline">Ctrl K</kbd>
				</button>
				{@render header?.()}
				{#if user}<UserMenu name={user.name} detail={user.detail} label={labels.account ?? user.name}>{@render userMenu?.()}</UserMenu>{/if}
			</div>
		</header>
		<main class={cn('min-w-0 flex-1 [view-transition-name:main]', wide ? 'flex flex-col p-3 md:p-4' : 'p-3 md:p-4')}>{@render children()}</main>
	</div>
</div>
