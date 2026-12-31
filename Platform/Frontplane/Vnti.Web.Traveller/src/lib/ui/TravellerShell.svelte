<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { NavItem } from '@vnti/ui/app-shell.svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import UserMenu from '@vnti/ui/user-menu.svelte';
	import { cn } from '@vnti/ui/utils';

	/**
	 * Frame of the signed-in traveller pages (ADR-054). A traveller uses a handful of pages, so instead of the
	 * government portal's sidebar: a glass top bar with the pages as pills (from lg), and on phones and tablets a
	 * bar at the bottom with the pages used most, the others in the account menu. Logical properties only, so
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
		/** The pages of the phone tab bar, at most five, with a short word where the page's own name is too long. */
		tabs: { href: string; label?: string }[];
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
	const tabItems = $derived(tabs.flatMap((tab) => items.filter((i) => i.href === tab.href).map((i) => ({ ...i, label: tab.label ?? i.label }))));
	const others = $derived(items.filter((i) => !tabs.some((tab) => tab.href === i.href)));
</script>

<div class="min-h-screen bg-background pb-[calc(5.25rem+env(safe-area-inset-bottom))] lg:pb-0">
	<header class="glass sticky top-0 z-30 border-b print:hidden">
		<div class="mx-auto flex h-14 max-w-7xl items-center gap-3 px-4">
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

	<main class="mx-auto max-w-7xl px-4 pt-3 [view-transition-name:main]">{@render children()}</main>
	{#if footer}<footer class="mx-auto max-w-7xl px-4 pt-6 pb-5 print:hidden">{@render footer()}</footer>{/if}

	<nav aria-label={labels.tabs} class="glass fixed inset-x-0 bottom-0 z-30 border-t pb-[env(safe-area-inset-bottom)] lg:hidden print:hidden">
		<!-- ADR-098 (Ahmad 31 December 2026): only the open page has its word, so no word is ever cut off; the others are read out. -->
		<ul class="mx-auto flex max-w-xl items-center justify-around gap-1 px-2">
			{#each tabItems as item (item.href)}
				{@const on = item.href === active}
				{@const Icon = item.icon}
				<li class={on ? 'min-w-0' : 'shrink-0'}>
					<a href={item.href} aria-current={on ? 'page' : undefined} aria-label={on ? undefined : item.label} class="flex h-18 items-center outline-none [&:focus-visible>span]:ring-[3px] [&:focus-visible>span]:ring-ring/60">
						<span class={cn('flex h-12 min-w-12 items-center justify-center gap-2.5 rounded-full transition-colors duration-200', on ? 'bg-primary px-5 font-semibold text-primary-foreground' : 'text-muted-foreground')}>
							{#if Icon}<Icon class="size-6.5 shrink-0" />{/if}
							{#if on}<span class="truncate text-[min(0.9375rem,18px)]">{item.label}</span>{/if}
						</span>
					</a>
				</li>
			{/each}
		</ul>
	</nav>
</div>
