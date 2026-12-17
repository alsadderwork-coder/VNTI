<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { NavItem } from '@vnti/ui/app-shell.svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import UserMenu from '@vnti/ui/user-menu.svelte';
	import { cn } from '@vnti/ui/utils';

	/**
	 * Frame of the signed-in traveller pages (ADR-054). A traveller uses a handful of pages, so instead of the
	 * government portal's sidebar: a glass top bar with the pages as pills (from lg), and on phones and tablets a
	 * tab bar at the bottom with the pages used most, the others in the account menu. Logical properties only, so
	 * Arabic mirrors without extra rules.
	 */
	let {
		brand,
		subtitle,
		items,
		tabs,
		current,
		user,
		labels,
		header,
		menu,
		footer,
		children
	}: {
		brand: string;
		subtitle?: string;
		items: NavItem[];
		/** The hrefs shown in the phone tab bar, at most five. */
		tabs: string[];
		current: string;
		user: { name: string; detail?: string };
		labels: { main: string; tabs: string; account: string };
		header?: Snippet;
		/** Extra content of the account menu, such as sign-out. */
		menu?: Snippet;
		footer?: Snippet;
		children: Snippet;
	} = $props();

	const active = $derived(items.filter((i) => current === i.href || current.startsWith(i.href + '/')).sort((a, b) => b.href.length - a.href.length)[0]?.href);
	const tabItems = $derived(tabs.map((h) => items.find((i) => i.href === h)).filter((i): i is NavItem => !!i));
	const others = $derived(items.filter((i) => !tabs.includes(i.href)));
</script>

<div class="min-h-screen bg-background pb-[calc(4.75rem+env(safe-area-inset-bottom))] lg:pb-0">
	<header class="glass sticky top-0 z-30 border-b print:hidden">
		<div class="mx-auto flex h-16 max-w-7xl items-center gap-3 px-4 sm:px-6">
			<a href="/" class="flex min-w-0 items-center gap-2.5 leading-tight" aria-label={brand}>
				<BrandMark class="size-9" />
				<span class="grid min-w-0 max-sm:hidden">
					<span class="truncate text-[0.9375rem] font-semibold tracking-tight">{brand}</span>
					{#if subtitle}<span class="truncate text-xs text-muted-foreground">{subtitle}</span>{/if}
				</span>
			</a>
			<nav aria-label={labels.main} class="mx-auto hidden items-center gap-0.5 rounded-full border bg-card/70 p-1 shadow-soft lg:flex">
				{#each items as item (item.href)}
					{@const on = item.href === active}
					{@const Icon = item.icon}
					<a
						href={item.href}
						aria-current={on ? 'page' : undefined}
						class={cn(
							'inline-flex h-9 items-center gap-2 rounded-full px-3.5 text-sm whitespace-nowrap text-muted-foreground transition-colors duration-200 hover:text-foreground',
							on && 'bg-foreground font-medium text-background shadow-soft hover:text-background'
						)}>
						{#if Icon}<Icon class="size-4 shrink-0 max-xl:hidden" />{/if}{item.label}
					</a>
				{/each}
			</nav>
			<div class="ms-auto flex shrink-0 items-center gap-1 lg:ms-0">
				{@render header?.()}
				<UserMenu name={user.name} detail={user.detail} label={labels.account}>
					<nav class="grid gap-0.5 lg:hidden" aria-label={labels.main}>
						{#each others as item (item.href)}
							{@const Icon = item.icon}
							<a href={item.href} aria-current={item.href === active ? 'page' : undefined} class="flex min-h-10 items-center gap-3 rounded-md px-2 text-sm hover:bg-muted aria-[current=page]:font-semibold">
								{#if Icon}<Icon class="size-4 text-muted-foreground" />{/if}{item.label}
							</a>
						{/each}
					</nav>
					{@render menu?.()}
				</UserMenu>
			</div>
		</div>
	</header>

	<main class="mx-auto max-w-6xl px-4 pt-5 sm:px-6 sm:pt-8 [view-transition-name:main]">{@render children()}</main>
	{#if footer}<footer class="mx-auto max-w-6xl px-4 pt-12 pb-8 sm:px-6 print:hidden">{@render footer()}</footer>{/if}

	<nav aria-label={labels.tabs} class="glass fixed inset-x-0 bottom-0 z-30 border-t pb-[env(safe-area-inset-bottom)] lg:hidden print:hidden">
		<ul class="mx-auto grid max-w-xl" style:grid-template-columns="repeat({tabItems.length}, minmax(0, 1fr))">
			{#each tabItems as item (item.href)}
				{@const on = item.href === active}
				{@const Icon = item.icon}
				<li>
					<a href={item.href} aria-current={on ? 'page' : undefined} class={cn('group flex h-16 flex-col items-center justify-center gap-1 text-[0.6875rem] leading-none text-muted-foreground transition-colors', on && 'font-semibold text-foreground')}>
						<span class={cn('flex h-7 w-12 items-center justify-center rounded-full transition-colors duration-200', on && 'bg-primary/12 text-primary')}>
							{#if Icon}<Icon class="size-5" />{/if}
						</span>
						<span class="max-w-full truncate px-1">{item.label}</span>
					</a>
				</li>
			{/each}
		</ul>
	</nav>
</div>
